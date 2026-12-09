#nullable enable
using System.Numerics;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.StepTrigger.Systems;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Contamination;

[TestFixture]
[NonParallelizable]
public sealed class ContaminationTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task HumanoidCarriesContaminationState()
    {
        var (mob, _) = await SpawnMob();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(mob), Is.True,
                "humanoids must carry the contamination state");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(mob).Level, Is.Zero,
                "a freshly spawned mob must be clean");
        });
    }

    [Test]
    public async Task BloodSplashStainsTheMobWithoutWettingIt()
    {
        var (mob, _) = await SpawnMob();

        await Server.WaitPost(() =>
        {
            var reactive = SEntMan.System<ReactiveSystem>();
            reactive.DoEntityReaction(mob, MakeSolution(BloodReagent, 10), ReactionMethod.Touch);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.Level, Is.GreaterThan(0f), "a blood splash must leave a stain");
            Assert.That(contamination.StainColor.R, Is.GreaterThan(0.4f).And.LessThan(0.7f),
                "the stain must take the blood reagent colour");

            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.Zero,
                "blood must not wet the mob: the states are independent");
        });
    }

    [Test]
    public async Task WaterWashesContaminationOff()
    {
        var (mob, _) = await SpawnMob();

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedContaminationSystem>().TryAddContamination(
                (mob, SEntMan.GetComponent<ContaminationComponent>(mob)), 0.8f, Color.Red);
        });

        await Server.WaitPost(() =>
        {
            var reactive = SEntMan.System<ReactiveSystem>();
            reactive.DoEntityReaction(mob, MakeSolution(WaterReagent, 20), ReactionMethod.Touch);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(mob).Level, Is.Zero,
                "20u of water must rinse off a stained mob");
        });
    }

    [Test]
    public async Task SteppingIntoBloodPuddleStainsTheMob()
    {
        var (mob, map) = await SpawnMob();
        EntityUid puddle = default;

        await Server.WaitPost(() =>
        {
            puddle = SSpawnAtPosition("PuddleBlood", new EntityCoordinates(map.Grid, Vector2.Zero));
            var ev = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref ev);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.Level, Is.GreaterThan(0f),
                "stepping into a blood puddle must stain the mob");
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.Zero,
                "a blood puddle must not wet the mob");
        });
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
