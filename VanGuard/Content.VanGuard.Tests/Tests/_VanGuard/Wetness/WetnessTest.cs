#nullable enable
using System.Numerics;
using Content.Server._VanGuard.Wetness;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.StepTrigger.Systems;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Wetness;

[TestFixture]
[NonParallelizable]
public sealed class WetnessTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task HumanoidCarriesWetnessState()
    {
        var (mob, _) = await SpawnMob();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WetnessComponent>(mob), Is.True,
                "humanoids must carry the wetness state");
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.Zero,
                "a freshly spawned mob must be dry");
        });
    }

    [Test]
    public async Task WaterTouchWetsTheMob()
    {
        var (mob, _) = await SpawnMob();

        await Server.WaitPost(() =>
        {
            var reactive = SEntMan.System<ReactiveSystem>();
            var solution = MakeSolution(WaterReagent, 20);
            reactive.DoEntityReaction(mob, solution, ReactionMethod.Touch);
        });

        await Server.WaitAssertion(() =>
        {
            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            Assert.That(wetness.Level, Is.GreaterThan(0.5f),
                "20u of water should soak a humanoid through the Reactive water reaction");
            Assert.That(wetness.VisualLevel, Is.GreaterThanOrEqualTo(WetnessLevel.Wet));
        });
    }

    [Test]
    public async Task WetnessDriesOutOnItsOwn()
    {
        var (mob, _) = await SpawnMob();

        await Server.WaitPost(() =>
        {
            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            wetness.DryingRate = 0.5f;
            SEntMan.System<WetnessSystem>().SetWetness((mob, wetness), 1f);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.EqualTo(1f).Within(0.001f));
        });

        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            Assert.That(wetness.Level, Is.Zero, "a 0.5/s drying rate must empty a soaked mob in ~2s");
            Assert.That(wetness.VisualLevel, Is.EqualTo(WetnessLevel.Dry));
        });
    }

    [Test]
    public async Task SteppingIntoWaterPuddleWetsTheMob()
    {
        var (mob, map) = await SpawnMob();
        EntityUid puddle = default;

        await Server.WaitPost(() =>
        {
            puddle = SSpawnAtPosition("Puddle", new EntityCoordinates(map.Grid, Vector2.Zero));
            var puddles = SEntMan.System<PuddleSystem>();
            Assert.That(puddles.TryAddSolution(puddle, MakeSolution(WaterReagent, 50), sound: false), Is.True,
                "test puddle must accept water");
            RaiseStep(puddle, mob);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.GreaterThan(0.2f),
                "stepping into a water puddle must wet the mob");
        });
    }

    [Test]
    public async Task StandingOnAWaterTileWetsTheCharacter()
    {
        var (mob, map) = await SpawnMob();

        await Server.WaitPost(() =>
        {
            SSpawnAtPosition("FloorWaterEntity", new EntityCoordinates(map.Grid, Vector2.Zero));
        });

        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.GreaterThan(0f),
                "standing on a water tile must wet the character");
        });
    }

    [Test]
    public async Task SteppingIntoWaterPuddleDoesNotMakeTheMobDirty()
    {
        var (mob, map) = await SpawnMob();

        await Server.WaitPost(() =>
        {
            var puddle = SSpawnAtPosition("Puddle", new EntityCoordinates(map.Grid, Vector2.Zero));
            var puddles = SEntMan.System<PuddleSystem>();
            Assert.That(puddles.TryAddSolution(puddle, MakeSolution(WaterReagent, 50), sound: false), Is.True);
            RaiseStep(puddle, mob);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<Content.Shared._VanGuard.Contamination.ContaminationComponent>(mob);
            Assert.That(contamination.Level, Is.Zero, "water must not stain the mob");
        });
    }

    /// <summary>
    /// Raises the step trigger that puddles use for slipping, which is also what wetting hooks into.
    /// </summary>
    private void RaiseStep(EntityUid puddle, EntityUid tripper)
    {
        var ev = new StepTriggeredOnEvent(puddle, tripper);
        SEntMan.EventBus.RaiseLocalEvent(puddle, ref ev);
    }

    private static Solution MakeSolution(ProtoId<ReagentPrototype> reagent, int amount)
    {
        var solution = new Solution();
        solution.AddReagent(reagent, FixedPoint2.New(amount));
        return solution;
    }

    private async Task<(EntityUid Mob, TestMapData Map)> SpawnMob()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() => mob = SSpawnAtPosition("MobHuman", map.GridCoords));
        await RunTicksSync(3);

        return (mob, map);
    }
}
