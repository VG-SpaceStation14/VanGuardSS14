using Content.Shared._VanGuard.Blood;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VanGuard.Blood;

/// <summary>
/// Cleans blood splashes and footprints on a single tile, for tile reactions such as space cleaner
/// foam and cleaning grenades.
/// </summary>
public sealed partial class SplatCleanerSystem : EntitySystem
{
    private static readonly ProtoId<ReagentPrototype> Water = "Water";

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>
    /// Removes splashes and footprints on the tile, spending <paramref name="cost"/> per removed
    /// entity from <paramref name="budget"/>.
    /// </summary>
    public FixedPoint2 CleanTile(TileRef tile, FixedPoint2 cost, FixedPoint2 budget)
    {
        if (budget <= 0 || !TryComp<MapGridComponent>(tile.GridUid, out var grid))
            return FixedPoint2.Zero;

        var cleaned = FixedPoint2.Zero;

        var splats = EntityQueryEnumerator<SplatComponent>();
        while (splats.MoveNext(out var uid, out _))
        {
            if (cleaned + cost > budget)
                break;

            if (!IsOnTile(uid, tile, grid))
                continue;

            CleanSplat(uid);
            cleaned += cost;
        }

        var prints = EntityQueryEnumerator<FootprintComponent>();
        while (prints.MoveNext(out var uid, out _))
        {
            if (cleaned + cost > budget)
                break;

            if (!IsOnTile(uid, tile, grid))
                continue;

            CleanSplat(uid);
            cleaned += cost;
        }

        return cleaned;
    }

    /// <summary>
    /// Liquid stains and footprints become water and fade like a puddle; a wall splash has no
    /// puddle and is removed outright.
    /// </summary>
    private void CleanSplat(EntityUid uid)
    {
        if (!TryComp<PuddleComponent>(uid, out var puddle)
            || !_solutions.TryGetSolution(uid, puddle.SolutionName, out var solutionEnt, out var solution))
        {
            QueueDel(uid);
            return;
        }

        solution.RemoveAllSolution();
        solution.AddReagent(Water, 1);
        _solutions.UpdateChemicals(solutionEnt.Value);
    }

    private bool IsOnTile(EntityUid uid, TileRef tile, MapGridComponent grid)
    {
        var xform = Transform(uid);
        if (xform.GridUid != tile.GridUid)
            return false;

        // Wall splashes sit on the boundary between the wall tile and the room tile, so accept
        // anything close enough to either centre instead of relying on tile rounding.
        var tileCenter = _maps.GridTileToWorldPos(tile.GridUid, grid, tile.GridIndices);
        var position = _transform.GetWorldPosition(xform);
        return (position - tileCenter).Length() <= 0.9f;
    }
}
