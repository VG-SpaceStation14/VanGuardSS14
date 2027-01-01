#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._VanGuard.Explosion.Components;
using Content.Shared._VanGuard.Particles;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using System.Linq;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class ExplosionVfxTest : GameTest
{
    [Test]
    public async Task ExplosionVfxPrototypesAndShadersExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("ExplosionFire")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("SmokeCloud")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("ExplosionSoot")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("ChemicalFoam")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("ExplosionSmoke")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ParticleEffectPrototype>("ExplosionSparks")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ParticleEffectPrototype>("ExplosionDebris")), Is.True);
        });

        var map = await Pair.CreateTestMap();
        EntityUid smoke = default;
        await Server.WaitPost(() => smoke = SSpawnAtPosition("ExplosionSmoke", map.GridCoords));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<SmokeCloudComponent>(smoke), Is.True));
    }

    [Test]
    public async Task ExplosionCreatesSootAftermath()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            target = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.System<ExplosionSystem>().QueueExplosion(
                target, "Default", 6f, 1f, 6f, addLog: false);
        });

        var foundSoot = false;

        for (var i = 0; i < 30 && !foundSoot; i++)
        {
            await RunTicksSync(10);
            await Server.WaitAssertion(() =>
                foundSoot = SEntMan.HasComponent<SootGridComponent>(map.Grid.Owner));
        }

        Assert.That(foundSoot, Is.True, "Explosion soot was not spawned in time.");
    }
}
