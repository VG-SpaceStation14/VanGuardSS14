#nullable enable
using System.Numerics;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Atmos.Components;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.Effects;

[TestFixture]
[NonParallelizable]
public sealed class BurningSmokeTest : GameTest
{
    private const string PuffPrototype = "EffectBurningSmoke";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task BurningPaperEmitsClientSideSmoke()
    {
        var paper = await SpawnPaper();

        Assert.That(await CountClientPuffs(), Is.Zero, "idle paper must not smoke");

        await Ignite(paper);
        await RunTicksSync(10);

        Assert.That(await CountClientPuffs(), Is.GreaterThan(0),
            "a burning entity must spawn client-side smoke puffs");
        Assert.That(await CountServerPuffs(), Is.Zero,
            "smoke puffs must not exist on the server");
    }

    [Test]
    public async Task ExtinguishingStopsSmokeAndPuffsExpire()
    {
        var paper = await SpawnPaper();
        await Ignite(paper);
        await RunTicksSync(10);

        Assert.That(await CountClientPuffs(), Is.GreaterThan(0));

        await Server.WaitPost(() =>
        {
            var flammable = SEntMan.GetComponent<FlammableComponent>(paper);
            Assert.That(SEntMan.System<FlammableSystem>().TryExtinguish((paper, flammable)), Is.True);
        });

        await RunSeconds(3.5f);
        Assert.That(await CountClientPuffs(), Is.Zero,
            "no new puffs may spawn after extinguishing and old ones must expire");
    }

    [Test]
    public async Task FlammableEntityWithoutAppearanceDoesNotError()
    {
        var map = await Pair.CreateTestMap();
        EntityUid envelope = default;

        await Server.WaitPost(() =>
        {
            envelope = SSpawnAtPosition("Envelope", new EntityCoordinates(map.Grid, Vector2.Zero));
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FlammableComponent>(envelope), Is.True);
            Assert.That(SEntMan.HasComponent<AppearanceComponent>(envelope), Is.False);
        });

        await Client.WaitAssertion(() =>
        {
            var clientEnvelope = ToClientUid(envelope);
            Assert.That(CEntMan.HasComponent<FlammableComponent>(clientEnvelope), Is.True);
            Assert.That(CEntMan.HasComponent<AppearanceComponent>(clientEnvelope), Is.False);
        });

        Assert.That(await CountClientPuffs(), Is.Zero);
    }

    private async Task<EntityUid> SpawnPaper()
    {
        var map = await Pair.CreateTestMap();
        EntityUid paper = default;

        await Server.WaitPost(() =>
        {
            paper = SSpawnAtPosition("Paper", new EntityCoordinates(map.Grid, Vector2.Zero));
        });

        await RunTicksSync(3);
        return paper;
    }

    private async Task Ignite(EntityUid paper)
    {
        await Server.WaitPost(() =>
        {
            var flammable = SEntMan.GetComponent<FlammableComponent>(paper);
            SEntMan.System<FlammableSystem>().SetFireStacks((paper, flammable), 5f, ignite: true);
        });
    }

    private async Task<int> CountClientPuffs()
    {
        var count = 0;
        await Client.WaitAssertion(() =>
        {
            var query = CEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == PuffPrototype)
                    count++;
            }
        });

        return count;
    }

    private async Task<int> CountServerPuffs()
    {
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == PuffPrototype)
                    count++;
            }
        });

        return count;
    }
}
