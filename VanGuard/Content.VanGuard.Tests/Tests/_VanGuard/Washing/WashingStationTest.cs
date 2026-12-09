#nullable enable
using System.Linq;
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Verbs;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Washing;

[TestFixture]
[NonParallelizable]
public sealed class WashingStationTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task WashingAtSinkWetsAndCleans()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("Sink", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));

            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination((mob, contamination), 0.8f, Color.Red);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var ev = new GetVerbsEvent<InteractionVerb>(mob, sink, null, null, true, true, true, []);
            SEntMan.EventBus.RaiseLocalEvent(sink, ev);

            Assert.That(ev.Verbs, Is.Not.Empty, "a filled sink must offer a wash verb");
            ev.Verbs.First().Act!();
        });

        await RunSeconds(3.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WetnessComponent>(mob).Level, Is.GreaterThan(0.5f),
                "washing must soak the mob");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(mob).Level, Is.Zero,
                "washing must rinse contamination off");
        });
    }

    [Test]
    public async Task EmptySinkOffersNoWashVerb()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid sink = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            sink = SSpawnAtPosition("SinkEmpty", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var ev = new GetVerbsEvent<InteractionVerb>(mob, sink, null, null, true, true, true, []);
            SEntMan.EventBus.RaiseLocalEvent(sink, ev);

            Assert.That(ev.Verbs, Is.Empty, "a sink without water must not offer a wash verb");
        });
    }
}
