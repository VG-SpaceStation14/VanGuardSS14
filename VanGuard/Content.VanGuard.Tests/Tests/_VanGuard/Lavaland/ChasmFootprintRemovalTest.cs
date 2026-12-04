#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting;

namespace Content.VanGuard.Tests.Tests._VanGuard.Lavaland;

/// <summary>
/// Covers footprints/tracks on chasm tiles: a tile that becomes a chasm
/// (<see cref="Content.Shared.Chasm.ChasmComponent"/>) must swallow the foot
/// and drag marks that were left on it earlier, and no new marks may appear
/// there. Prints on neighbouring floor tiles are unaffected.
/// </summary>
[TestFixture]
public sealed class ChasmFootprintRemovalTest : GameTest
{
    private const string ChasmProto = "FloorChasmEntity";

    /// <summary>
    /// The regression sequence: footprints exist first, then the tile becomes a
    /// chasm, then the footprints on that tile are gone while neighbouring
    /// prints survive.
    /// </summary>
    [Test]
    public async Task ChasmRemovesPreExistingFootprintsOnItsTile()
    {
        var server = Server;
        var map = await CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();

        await server.WaitPost(() =>
        {
            SetPlating(server, mapSystem, map);

            // Two tracks on the tile that will become a chasm, one on the
            // neighbouring floor tile. Prints carry liquid like real ones do,
            // otherwise the puddle system discards them as empty.
            SpawnPrint(map, "Footstep", new Vector2i(0, 0));
            SpawnPrint(map, "DragMark", new Vector2i(0, 0));
            SpawnPrint(map, "Footstep", new Vector2i(-1, 0));
        });

        await RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(CountPrintsOn(map, new Vector2i(0, 0)), Is.EqualTo(2),
                "Expected the two pre-placed tracks on the target tile.");
            Assert.That(CountPrintsOn(map, new Vector2i(-1, 0)), Is.EqualTo(1),
                "Expected the neighbouring track before the chasm appears.");
        });

        // The tile becomes a chasm after the footprints already exist.
        await server.WaitPost(() =>
        {
            SEntMan.SpawnEntity(ChasmProto, new EntityCoordinates(map.Grid, new Vector2i(0, 0)));
        });

        await RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(CountPrintsOn(map, new Vector2i(0, 0)), Is.Zero,
                "Footprints that existed before the tile became a chasm must be removed.");
            Assert.That(CountPrintsOn(map, new Vector2i(-1, 0)), Is.EqualTo(1),
                "Footprints on neighbouring floor tiles must not be removed.");
        });
    }

    /// <summary>
    /// A wet walker still leaves footprints on ordinary floor tiles, but never
    /// on a chasm tile.
    /// </summary>
    [Test]
    public async Task NoNewFootprintsOnChasmTile()
    {
        var server = Server;
        var map = await CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var transforms = SEntMan.System<SharedTransformSystem>();

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            SetPlating(server, mapSystem, map);

            // (1, 0) is a chasm tile; (0, 0) and (0, 1) are ordinary plating.
            SEntMan.SpawnEntity(ChasmProto, new EntityCoordinates(map.Grid, new Vector2i(1, 0)));

            var gravity = SEntMan.TryGetComponent<GravityComponent>(map.Grid, out var existing)
                ? existing
                : SEntMan.AddComponent<GravityComponent>(map.Grid);
            gravity!.Enabled = true;

            mob = SEntMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, new Vector2i(0, 0)));
        });

        await RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var emitter = SEntMan.GetComponent<FootprintEmitterComponent>(mob);
            Assert.That(solutions.ResolveSolution(mob, emitter.FootsSolutionName, ref emitter.FootsSolution, out _), Is.True);

            var foots = emitter.FootsSolution!.Value;
            solutions.ForceAddSolution(foots, new Solution("Blood", 2));
            Assert.That(foots.Comp.Solution.Volume.Float(), Is.GreaterThan(0f),
                "The walker must carry liquid to leave tracks.");
        });

        // Step onto an ordinary tile: the walker must leave a footprint there.
        await server.WaitPost(() => transforms.SetLocalPosition(mob, new Vector2(0, 1)));
        await RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(CountPrintsOn(map, new Vector2i(0, 1)), Is.EqualTo(1),
                "A wet walker must still leave footprints on ordinary floor tiles.");
        });

        // Step onto the chasm tile: no footprint may appear there.
        await server.WaitPost(() => transforms.SetLocalPosition(mob, new Vector2(1, 0)));
        await RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(CountPrintsOn(map, new Vector2i(1, 0)), Is.Zero,
                "No new footprints may be created on a chasm tile.");
            Assert.That(CountPrintsOn(map, new Vector2i(0, 1)), Is.EqualTo(1),
                "Existing footprints on ordinary floor tiles must stay.");
        });
    }

    /// <summary>
    /// Spawns a footprint/track entity and fills its solution like the real
    /// emitter does; an empty print is discarded by the puddle system.
    /// </summary>
    private void SpawnPrint(TestMapData map, string proto, Vector2i pos)
    {
        var uid = SEntMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, pos));
        var print = SEntMan.GetComponent<FootprintComponent>(uid);
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.ResolveSolution(uid, print.ContainerName, ref print.SolutionContainer, out _), Is.True);
        solutions.ForceAddSolution(print.SolutionContainer!.Value, new Solution("Blood", 0.5));
    }

    private static void SetPlating(
        RobustIntegrationTest.ServerIntegrationInstance server,
        SharedMapSystem mapSystem,
        TestMapData map)
    {
        var grid = map.Grid;
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
                mapSystem.SetTile(grid, new Vector2i(x, y), new Tile(GetTileId(server, "Plating")));
        }
    }

    private int CountPrintsOn(TestMapData map, Vector2i indices)
    {
        var mapSystem = Server.System<SharedMapSystem>();
        var grid = map.Grid;
        var count = 0;

        var query = SEntMan.EntityQueryEnumerator<FootprintComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var coords = SEntMan.GetComponent<TransformComponent>(uid).Coordinates;
            if (mapSystem.GetTileRef(grid, coords).GridIndices == indices)
                count++;
        }

        return count;
    }

    private static ushort GetTileId(RobustIntegrationTest.ServerIntegrationInstance server, string tileName)
    {
        var defMan = server.ResolveDependency<ITileDefinitionManager>();
        Assert.That(defMan.TryGetDefinition(tileName, out var def), $"Unknown tile: {tileName}");
        return def!.TileId;
    }
}
