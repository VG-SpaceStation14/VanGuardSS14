#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._VanGuard.Particles;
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
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task BurningPaperEmitsClientSideSmoke()
    {
        var paper = await SpawnPaper();
        await AttachViewer(paper);

        Assert.That(await CountClientParticles(), Is.Zero, "idle paper must not smoke");

        await Ignite(paper);
        await RunTicksSync(5);
        await AdvanceParticles(0.5f);

        Assert.That(await CountClientParticles(), Is.GreaterThan(0),
            "a burning entity must emit client-side smoke particles");
    }

    [Test]
    public async Task ExtinguishingStopsSmokeAndPuffsExpire()
    {
        var paper = await SpawnPaper();
        await AttachViewer(paper);
        await Ignite(paper);
        await RunTicksSync(5);
        await AdvanceParticles(0.5f);

        Assert.That(await CountClientParticles(), Is.GreaterThan(0));

        await Server.WaitPost(() =>
        {
            var flammable = SEntMan.GetComponent<FlammableComponent>(paper);
            Assert.That(SEntMan.System<FlammableSystem>().TryExtinguish((paper, flammable)), Is.True);
        });

        await RunTicksSync(5);
        await AdvanceParticles(3.5f);
        Assert.That(await CountClientParticles(), Is.Zero,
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

        Assert.That(await CountClientParticles(), Is.Zero);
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

    private async Task AdvanceParticles(float seconds)
    {
        await Client.WaitAssertion(() =>
        {
            var particles = CEntMan.System<ParticleSystem>();
            var remaining = seconds;
            while (remaining > 0f)
            {
                var dt = MathF.Min(remaining, 1f / 60f);
                particles.FrameUpdate(dt);
                remaining -= dt;
            }
        });
    }

    private async Task AttachViewer(EntityUid target)
    {
        await Server.WaitPost(() =>
        {
            var viewer = SSpawnAtPosition("MobHuman", SEntMan.GetComponent<TransformComponent>(target).Coordinates);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, viewer, force: true);
        });
        await RunTicksSync(5);
    }

    private async Task<int> CountClientParticles()
    {
        var count = 0;
        await Client.WaitAssertion(() =>
        {
            var particles = CEntMan.System<ParticleSystem>();
            count = particles.GetEmitters().Sum(emitter => emitter.Particles.Count(particle => particle.Alive));
        });

        return count;
    }
}
