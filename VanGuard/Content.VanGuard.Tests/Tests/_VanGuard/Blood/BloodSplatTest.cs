#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Chemistry.Components;
using Content.Shared.Fluids;
using System.Numerics;
using Content.Shared._VanGuard.Blood;
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Forensics.Components;
using Content.Shared.Interaction;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Forensics.Systems;
using Content.Shared.Medical;
using Content.Shared.Projectiles;
using Content.Shared.Chemistry.Reagent;
using Content.Server.Chemistry.TileReactions;
using Content.Shared.Fluids.Components;
using Robust.Shared.Map.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Melee.Events;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._VanGuard.Blood;

[TestFixture]
[NonParallelizable]
public sealed class BloodSplatTest : GameTest
{
    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";
    private static readonly ProtoId<ReagentPrototype> CleanerReagent = "SpaceCleaner";
    private static readonly ProtoId<ReagentPrototype> VoxBlood = "AmmoniaBlood";
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task TouchingAWallWithBloodyHandsLeavesBloodAndEvidence()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "TEST-DNA");

            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            var decal = FindWallSplat(wall);
            Assert.That(decal, Is.Not.Null, "bloody hands must leave a splash on the wall");
            var bloodColor = SProtoMan.Index(BloodReagent).SubstanceColor;
            Assert.That(SEntMan.GetComponent<SplatComponent>(decal!.Value).Color, Is.EqualTo(bloodColor),
                "the splash must keep the colour of the blood it came from");

            var forensics = SEntMan.GetComponent<ForensicsComponent>(decal!.Value);
            Assert.That(forensics.DNAs, Does.Contain("TEST-DNA"), "the splash must keep the DNA as evidence");

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.HandLevel, Is.LessThan(1f), "leaving a splash must use up hand blood");
        });
    }

    [Test]
    public async Task CleanHandsDoNotLeaveBlood()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindWallSplat(wall), Is.Null, "clean hands must not leave blood on a wall");
        });
    }

    [Test]
    public async Task WallSplashIsAPuddleAtTheWallBase()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "WALL-DNA");
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            var decal = FindWallSplat(wall);
            Assert.That(decal, Is.Not.Null);
            Assert.That(SEntMan.HasComponent<PuddleComponent>(decal!.Value), Is.True,
                "a wall splash must be a puddle so it cleans and evaporates like one");
        });
    }

    [Test]
    public async Task BloodyHitSplattersTheFloorAndTheWallAhead()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid wall = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            wall = SSpawnAtPosition("WallSolid", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, attacker, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(attacker, ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.GreaterThan(0),
                "a bloody hit must leave a splash on the floor under the victim");
            Assert.That(FindWallSplat(wall), Is.Not.Null,
                "the splash flying forward must land on the wall ahead");
        });
    }

    [Test]
    public async Task FloorSplatAppearsAfterTheLandingAnimation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunTicksSync(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.Zero,
                "the static splash must not appear before the landing animation finishes");
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.GreaterThan(0),
                "the splash must appear once the landing animation is done");
        });
    }

    [Test]
    public async Task SplatterLandsOnTheWallInTheHitDirection()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid southWall = default;
        EntityUid eastWall = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, new Vector2(0f, 1f)));
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            southWall = SSpawnAtPosition("WallSolid", new EntityCoordinates(map.Grid, new Vector2(0f, -1f)));
            eastWall = SSpawnAtPosition("WallSolid", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(0f, -1f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindWallSplat(southWall), Is.Not.Null,
                "a southward hit must splash the wall to the south");
            Assert.That(FindWallSplat(eastWall), Is.Null,
                "a wall to the side must not catch the blood");
        });
    }

    [Test]
    public async Task SplatAnimationFacesTheHitDirection()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            var splat = FindFloorSplat(victim);
            Assert.That(splat, Is.Not.Null);

            var rotation = SEntMan.GetComponent<TransformComponent>(splat!.Value).LocalRotation;
            Assert.That(rotation.Theta, Is.EqualTo(Math.PI / 2).Within(0.1),
                "an eastward hit must use the east-facing splatter frame");
        });
    }

    [Test]
    public async Task BloodSplatArtSupportsContinuousRotation()
    {
        await Client.WaitAssertion(() =>
        {
            var rsi = Client.Resolve<IResourceCache>().GetResource<RSIResource>(
                new ResPath("/Textures/_VanGuard/Effects/blood_splats.rsi"));

            foreach (var state in new[]
                     {
                         "splatter1",
                         "splatter2",
                         "splatter3",
                         "impact1",
                         "impact2",
                         "impact3",
                     })
            {
                Assert.That(rsi.RSI.TryGetState(state, out var data), Is.True,
                    $"the blood splat RSI is missing the {state} state");
                Assert.That(data!.RsiDirections, Is.EqualTo(RsiDirectionType.Dir1),
                    $"{state} must be single-direction so it can rotate to the exact flight angle");
            }
        });
    }

    [Test]
    public async Task FloorSplatRotatesToTheExactDiagonalFlightAngle()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 1f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            var splat = FindFloorSplat(victim);
            Assert.That(splat, Is.Not.Null);

            var rotation = SEntMan.GetComponent<TransformComponent>(splat!.Value).LocalRotation;
            Assert.That(rotation.Theta, Is.EqualTo(Math.PI * 3d / 4d).Within(0.1),
                "a diagonal hit must rotate the splat to that exact angle instead of snapping to a cardinal direction");
        });
    }

    [Test]
    public async Task SpeciesBloodKeepsItsColourInSplashes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobVox", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            var splat = FindFloorSplat(victim);
            Assert.That(splat, Is.Not.Null, "a vox hit must leave a floor splash");

            var expected = SProtoMan.Index(VoxBlood).SubstanceColor;
            var color = SEntMan.GetComponent<SplatComponent>(splat!.Value).Color;

            Assert.That(color.R, Is.EqualTo(expected.R).Within(0.05f), "vox blood must stay blue");
            Assert.That(color.G, Is.EqualTo(expected.G).Within(0.05f));
            Assert.That(color.B, Is.EqualTo(expected.B).Within(0.05f));
        });
    }

    [Test]
    public async Task CleanerReactionWipesWallSplashAtTheWallBase()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "WALL-CLEAN-DNA");
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        EntityUid? splat = null;
        await Server.WaitAssertion(() => splat = FindWallSplat(wall));
        Assert.That(splat, Is.Not.Null);

        await Server.WaitAssertion(() =>
        {
            var mobXform = SEntMan.GetComponent<TransformComponent>(mob);
            Assert.That(mobXform.GridUid, Is.Not.Null);
            var gridUid = mobXform.GridUid!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);
            var maps = SEntMan.System<SharedMapSystem>();
            var tile = maps.GetTileRef((gridUid, grid), mobXform.Coordinates);
            var reagent = SProtoMan.Index(CleanerReagent);
            var cleaner = new CleanDecalsReaction();

            var cleaned = cleaner.TileReact(tile, reagent, FixedPoint2.New(30), SEntMan, null);
            Assert.That(cleaned, Is.GreaterThan(FixedPoint2.Zero),
                "cleaner grenades must reach a splash sitting at the wall base");
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(HasReagent(splat!.Value, "Blood"), Is.False, "the wall splash must be cleaned");
            Assert.That(HasReagent(splat.Value, "Water"), Is.True, "the cleaned wall splash becomes water");
        });

        await RunSeconds(6f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(splat!.Value), Is.False, "the wall splash must evaporate");
        });
    }

    [Test]
    public async Task CleanerReactionWipesSplashesAndFootprints()
    {
        var map = await Pair.CreateTestMap();

        EntityUid splat = default;
        EntityUid footprint = default;
        var cleaner = new CleanDecalsReaction();

        await Server.WaitPost(() =>
        {
            splat = SSpawnAtPosition("BloodSplatFloor1", map.GridCoords);
            footprint = SSpawnAtPosition("Footstep", map.GridCoords);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var grid = SEntMan.GetComponent<MapGridComponent>(map.Grid);
            var maps = SEntMan.System<SharedMapSystem>();
            var tile = maps.GetTileRef((map.Grid, grid), map.GridCoords);
            var reagent = SProtoMan.Index(CleanerReagent);

            var cleaned = cleaner.TileReact(tile, reagent, FixedPoint2.New(30), SEntMan, null);
            Assert.That(cleaned, Is.GreaterThan(FixedPoint2.Zero), "cleaner must react with the decals");
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(HasReagent(splat, "Blood"), Is.False, "cleaner grenades must clean the blood off floor splashes");
            Assert.That(HasReagent(splat, "Water"), Is.True, "a cleaned splash becomes water");
            Assert.That(HasReagent(footprint, "Blood"), Is.False, "cleaner grenades must clean footprints");
        });

        await RunSeconds(6f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(splat), Is.False, "a cleaned splash must evaporate like a puddle");
            Assert.That(SEntMan.EntityExists(footprint), Is.False, "a cleaned footprint must evaporate like a puddle");
        });
    }

    [Test]
    public async Task BulletHitsThrowBlood()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid bullet = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            bullet = SSpawnAtPosition("BulletDebug", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(25));
            var ev = new ProjectileHitEvent(damage, victim, attacker);
            SEntMan.EventBus.RaiseLocalEvent(bullet, ref ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.GreaterThan(0), "a bullet hit must throw blood");
        });
    }

    [Test]
    public async Task BloodyHitSplattersOnlyAfterEnoughDamage()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.Zero,
                "one light hit is not enough blood loss to throw a splash");
        });

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage,
                new Vector2(1f, 0f));
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountFloorSplats(victim), Is.GreaterThan(0),
                "enough accumulated damage must throw blood");
        });
    }

    [Test]
    public async Task WallBloodIsCappedPerWall()
    {
        var (mob, wall) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "CAP-DNA");

            for (var i = 0; i < 6; i++)
                SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            var center = SEntMan.GetComponent<TransformComponent>(wall).Coordinates;
            var count = 0;

            var query = SEntMan.EntityQueryEnumerator<SplatComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                var position = SEntMan.GetComponent<TransformComponent>(uid).Coordinates;
                if (position.TryDistance(SEntMan, center, out var distance) && distance <= 0.8f)
                    count++;
            }

            Assert.That(count, Is.LessThanOrEqualTo(4), "a wall must not accumulate an unbounded pile of splashes");
        });
    }

    [Test]
    public async Task ActivateInWorldWithAMopWipesWallBlood()
    {
        var (mob, wall) = await SpawnSetup();
        EntityUid mop = default;

        await Server.WaitPost(() =>
        {
            mop = SSpawnAtPosition("MopItem", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            var solutions = SEntMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
            var absorbent = SEntMan.GetComponent<AbsorbentComponent>(mop);
            Assert.That(solutions.TryGetSolution(mop, absorbent.SolutionName, out var mopSolution, out _), Is.True);
            solutions.ForceAddSolution(mopSolution!.Value, new Solution("Water", 10));

            MakeHandsBloody(mob, "E-DNA");
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        await Server.WaitPost(() =>
        {
            var ev = new UserActivateInWorldEvent(mob, wall, true);
            SEntMan.EventBus.RaiseLocalEvent(mop, ev, true);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var decal = FindWallSplat(wall);
            Assert.That(decal, Is.Not.Null);
            Assert.That(HasReagent(decal!.Value, "Blood"), Is.False, "E-key mopping must clean the blood");
            Assert.That(HasReagent(decal.Value, "Water"), Is.True, "the wall splash becomes water");
        });

        await RunSeconds(6f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindWallSplat(wall), Is.Null, "the watered wall splash must evaporate");
        });
    }

    [Test]
    public async Task UsingAMopOnAFloorSplatWipesIt()
    {
        var (mob, _) = await SpawnSetup();
        EntityUid splat = default;
        EntityUid mop = default;

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(mob).Coordinates;
            splat = SSpawnAtPosition("BloodSplatFloor1", coords);
            mop = SSpawnAtPosition("MopItem", coords);

            var solutions = SEntMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
            var absorbent = SEntMan.GetComponent<AbsorbentComponent>(mop);
            Assert.That(solutions.TryGetSolution(mop, absorbent.SolutionName, out var mopSolution, out _), Is.True);
            solutions.ForceAddSolution(mopSolution!.Value, new Solution("Water", 10));

            var ev = new AfterInteractEvent(mob, mop, splat, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(mop, ev, true);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(HasReagent(splat, "Blood"), Is.False, "a mop must clean the blood off a floor splash");
            Assert.That(HasReagent(splat, "Water"), Is.True, "a mopped splash becomes water");
        });

        await RunSeconds(6f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(splat), Is.False, "a mopped splash must evaporate like a puddle");
        });
    }

    [Test]
    public async Task SoapCleansWallBloodAndItsEvidence()
    {
        var (mob, wall) = await SpawnSetup();
        EntityUid soap = default;

        await Server.WaitPost(() =>
        {
            soap = SSpawnAtPosition("Soap", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            MakeHandsBloody(mob, "SOAP-DNA");
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        EntityUid? decal = null;
        await Server.WaitAssertion(() =>
        {
            decal = FindWallSplat(wall);
            Assert.That(decal, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<ForensicsComponent>(decal!.Value).DNAs, Does.Contain("SOAP-DNA"));
        });

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(decal!.Value).Coordinates;
            SEntMan.EventBus.RaiseLocalEvent(decal.Value, new InteractUsingEvent(mob, soap, decal.Value, coords));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(decal!.Value), Is.False,
                "soap must remove the splash together with its evidence");
        });
    }

    [Test]
    public async Task WashingHandsRemovesBlood()
    {
        var (mob, _) = await SpawnSetup();

        await Server.WaitPost(() =>
        {
            MakeHandsBloody(mob, "WASH-ME");

            SEntMan.System<Content.Shared._VanGuard.Washing.SharedWashingSystem>().Wash(mob, 0f, 1f);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.HandLevel, Is.Zero, "washing must clear blood off the hands");
            Assert.That(contamination.HandDna, Is.Empty, "washing must clear the hand DNA evidence");
        });
    }

    [Test]
    public async Task MopWipesWallBlood()
    {
        var (mob, wall) = await SpawnSetup();
        EntityUid mop = default;

        await Server.WaitPost(() =>
        {
            mop = SSpawnAtPosition("MopItem", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            var solutions = SEntMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
            var absorbent = SEntMan.GetComponent<AbsorbentComponent>(mop);
            Assert.That(solutions.TryGetSolution(mop, absorbent.SolutionName, out var mopSolution, out _), Is.True);
            solutions.ForceAddSolution(mopSolution!.Value, new Solution("Water", 10));

            MakeHandsBloody(mob, "MOP-DNA");
            SEntMan.EventBus.RaiseLocalEvent(wall, new InteractHandEvent(mob, wall));
        });

        await RunSeconds(1f);

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(wall).Coordinates;
            var ev = new AfterInteractEvent(mob, mop, wall, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(mop, ev, true);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var decal = FindWallSplat(wall);
            Assert.That(decal, Is.Not.Null);
            Assert.That(HasReagent(decal!.Value, "Blood"), Is.False, "a mop must clean the blood");
            Assert.That(HasReagent(decal.Value, "Water"), Is.True, "a mopped wall splash becomes water");
        });

        await RunSeconds(6f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindWallSplat(wall), Is.Null, "the watered wall splash must evaporate");
        });
    }

    private void MakeHandsBloody(EntityUid mob, string dna)
    {
        var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
        contamination.HandLevel = 1f;
        contamination.HandColor = Color.Red;
        contamination.HandReagents.Add("Blood");
        contamination.HandDna.Add(dna);
    }

    private EntityUid? FindWallSplat(EntityUid wall)
    {
        var center = SEntMan.GetComponent<TransformComponent>(wall).Coordinates;

        var query = SEntMan.EntityQueryEnumerator<SplatComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var position = SEntMan.GetComponent<TransformComponent>(uid).Coordinates;
            if (position.TryDistance(SEntMan, center, out var distance) && distance <= 0.8f)
                return uid;
        }

        return null;
    }

    private EntityUid? FindFloorSplat(EntityUid victim)
    {
        var center = SEntMan.GetComponent<TransformComponent>(victim).Coordinates;

        var query = SEntMan.EntityQueryEnumerator<SplatComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var parent = SEntMan.GetComponent<TransformComponent>(uid).ParentUid;
            if (parent == victim || SEntMan.HasComponent<Content.Shared.Wall.WallComponent>(parent))
                continue;

            var position = SEntMan.GetComponent<TransformComponent>(uid).Coordinates;
            if (!position.TryDistance(SEntMan, center, out var distance) || distance > 1.5f)
                continue;

            return uid;
        }

        return null;
    }

    private int CountFloorSplats(EntityUid victim)
    {
        var center = SEntMan.GetComponent<TransformComponent>(victim).Coordinates;
        var count = 0;

        var query = SEntMan.EntityQueryEnumerator<SplatComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var parent = SEntMan.GetComponent<TransformComponent>(uid).ParentUid;
            if (parent == victim || SEntMan.HasComponent<Content.Shared.Wall.WallComponent>(parent))
                continue;

            var position = SEntMan.GetComponent<TransformComponent>(uid).Coordinates;
            if (!position.TryDistance(SEntMan, center, out var distance) || distance > 1.5f)
                continue;

            count++;
        }

        return count;
    }

    private bool HasReagent(EntityUid uid, string reagent)
    {
        if (!SEntMan.TryGetComponent<PuddleComponent>(uid, out var puddle))
            return false;

        var solutions = SEntMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
        return solutions.TryGetSolution(uid, puddle.SolutionName, out _, out var solution)
               && solution.Contents.Any(entry => entry.Reagent.Prototype == reagent);
    }

    private async Task<(EntityUid Mob, EntityUid Wall)> SpawnSetup()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid wall = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            wall = SSpawnAtPosition("WallSolid", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
        });

        await RunTicksSync(3);
        return (mob, wall);
    }
}
