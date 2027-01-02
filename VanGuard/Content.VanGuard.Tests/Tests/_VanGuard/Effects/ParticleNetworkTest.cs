#nullable enable
using System.Numerics;
using System.Linq;
using Content.Client._VanGuard.Particles;
using Content.Client._VanGuard.Tools;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Effects;
using Content.Shared._VanGuard.Particles;
using Content.Shared._VanGuard.Tools;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Effects;

[TestFixture]
[NonParallelizable]
public sealed class ParticleNetworkTest : GameTest
{
    private static readonly ProtoId<ParticleEffectPrototype> SparkEffect = "VgSpark";
    private static readonly ProtoId<ParticleEffectPrototype> WeldingEffect = "VgWeldingSparks";
    private static readonly ProtoId<ParticleEffectPrototype> WeldingSmokeEffect = "VgWeldingSmoke";
    private static readonly ProtoId<ParticleEffectPrototype> ContactCrossEffect = "VgWeldingContactCross";
    private static readonly ProtoId<ParticleEffectPrototype> ContactDotEffect = "VgWeldingContactDot";

    [Test]
    public async Task ParticleRuntimeDefaultsAndPrototypesAreLoaded()
    {
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();

            Assert.That(cfg.GetCVar(CCVars.ParticleQuality), Is.EqualTo(3));
            Assert.That(cfg.GetCVar(CCVars.ParticleGlobalBudget), Is.EqualTo(8000));
            Assert.That(prototypes.HasIndex(SparkEffect), Is.True);
            Assert.That(prototypes.HasIndex(WeldingEffect), Is.True);
            Assert.That(prototypes.HasIndex(WeldingSmokeEffect), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ParticleEffectPrototype>("VgWeldingContactCross")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ParticleEffectPrototype>("VgWeldingContactDot")), Is.True);
        });
    }

    [Test]
    public async Task SparksRequestSpawnsPhysicalEntities()
    {
        var map = await Pair.CreateTestMap();
        await AttachViewer(map.GridCoords);

        await Server.WaitPost(() =>
        {
            SEntMan.System<SparksSystem>().DoSparks(map.GridCoords);
        });

        await RunTicksSync(5);

        Assert.That(await CountClientEmitters(SparkEffect), Is.Zero);
        Assert.That(await CountServerSparks(), Is.GreaterThan(0));
    }

    [Test]
    public async Task WeldingEventCreatesClientParticleEmitters()
    {
        var map = await Pair.CreateTestMap();
        EntityUid airlock = default;

        await Server.WaitPost(() =>
        {
            airlock = SSpawnAtPosition("Airlock", map.GridCoords);
        });
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WeldingSparksAnimationComponent>(airlock), Is.True);
        });

        NetEntity target = default;
        await Server.WaitPost(() => target = SEntMan.GetNetEntity(airlock));
        await Client.WaitAssertion(() =>
        {
            var ev = new SpawnedWeldingSparksEvent(target, WeldingEffect, TimeSpan.FromSeconds(2), 1);
            CEntMan.EventBus.RaiseEvent(EventSource.Network, ev);
        });

        await Client.WaitAssertion(() => CEntMan.System<WeldingSparksAnimationSystem>().FrameUpdate(1f / 60f));

        Assert.That(await CountClientEmitters(WeldingEffect), Is.EqualTo(1));
        Assert.That(await CountClientEmitters(WeldingSmokeEffect), Is.EqualTo(1));
        Assert.That(await CountClientEmitters(ContactCrossEffect) + await CountClientEmitters(ContactDotEffect), Is.EqualTo(1));
    }

    [Test]
    public async Task WeldingWorksWithoutDoorAnimationComponent()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            target = SSpawnAtPosition("MobHuman", map.GridCoords);
        });
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WeldingSparksAnimationComponent>(target), Is.False);
        });

        NetEntity netTarget = default;
        await Server.WaitPost(() => netTarget = SEntMan.GetNetEntity(target));
        await Client.WaitAssertion(() =>
        {
            var ev = new SpawnedWeldingSparksEvent(netTarget, WeldingEffect, TimeSpan.FromSeconds(2), 2);
            CEntMan.EventBus.RaiseEvent(EventSource.Network, ev);
        });

        Assert.That(await CountClientEmitters(WeldingEffect), Is.EqualTo(1));
        Assert.That(await CountClientEmitters(WeldingSmokeEffect), Is.EqualTo(1));
    }

    [Test]
    public async Task WeldingStopEventStopsEmitters()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            target = SSpawnAtPosition("Airlock", map.GridCoords);
        });
        await RunTicksSync(3);

        NetEntity netTarget = default;
        await Server.WaitPost(() => netTarget = SEntMan.GetNetEntity(target));
        await Client.WaitAssertion(() =>
        {
            var start = new SpawnedWeldingSparksEvent(netTarget, WeldingEffect, TimeSpan.FromSeconds(2), 3);
            CEntMan.EventBus.RaiseEvent(EventSource.Network, start);
            var stop = new StoppedWeldingSparksEvent(3);
            CEntMan.EventBus.RaiseEvent(EventSource.Network, stop);
        });

        var stopped = false;
        await Client.WaitAssertion(() =>
        {
            var particles = CEntMan.System<ParticleSystem>();
            var emitters = particles.GetEmitters()
                .Where(emitter => emitter.Proto.ID == WeldingEffect || emitter.Proto.ID == WeldingSmokeEffect)
                .ToArray();
            stopped = emitters.Length == 2 && emitters.All(emitter => emitter.Exhausted);
        });
        Assert.That(stopped, Is.True);
    }

    [Test]
    public async Task WeldingSeamOffsetFollowsDoorRotation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid airlock = default;

        await Server.WaitPost(() =>
        {
            airlock = SSpawnAtPosition("Airlock", map.GridCoords);
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(airlock, Angle.FromDegrees(90));
        });
        await RunTicksSync(3);

        MapCoordinates targetMap = default;
        Angle targetRotation = default;
        await Client.WaitAssertion(() =>
        {
            var clientTarget = ToClientUid(airlock);
            var xform = CEntMan.System<SharedTransformSystem>();
            targetMap = xform.GetMapCoordinates(clientTarget);
            targetRotation = xform.GetWorldRotation(clientTarget);
        });

        NetEntity netTarget = default;
        await Server.WaitPost(() => netTarget = SEntMan.GetNetEntity(airlock));
        await Client.WaitAssertion(() =>
        {
            var ev = new SpawnedWeldingSparksEvent(netTarget, WeldingEffect, TimeSpan.FromSeconds(2), 4);
            CEntMan.EventBus.RaiseEvent(EventSource.Network, ev);
        });

        var expected = targetMap.Position + targetRotation.RotateVec(new Vector2(0f, 0.5f));
        var found = false;
        await Client.WaitAssertion(() =>
        {
            var particles = CEntMan.System<ParticleSystem>();
            var emitter = particles.GetEmitters().FirstOrDefault(e => e.Proto.ID == WeldingEffect);
            Assert.That(emitter, Is.Not.Null);
            Assert.That(emitter!.MapCoords.Position.X, Is.EqualTo(expected.X).Within(0.05f));
            Assert.That(emitter.MapCoords.Position.Y, Is.EqualTo(expected.Y).Within(0.05f));
            found = true;
        });
        Assert.That(found, Is.True);
    }

    private async Task AttachViewer(EntityCoordinates coords)
    {
        await Server.WaitPost(() =>
        {
            var viewer = SSpawnAtPosition("MobHuman", coords);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, viewer, force: true);
        });
        await RunTicksSync(5);
    }

    private async Task<int> CountClientEmitters(ProtoId<ParticleEffectPrototype> effect)
    {
        var count = 0;
        await Client.WaitAssertion(() =>
        {
            var particles = CEntMan.System<ParticleSystem>();
            count = particles.GetEmitters().Count(emitter => emitter.Proto.ID == effect);
        });
        return count;
    }

    private async Task<int> CountServerSparks()
    {
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "ESEffectSparks")
                    count++;
            }
        });
        return count;
    }
}
