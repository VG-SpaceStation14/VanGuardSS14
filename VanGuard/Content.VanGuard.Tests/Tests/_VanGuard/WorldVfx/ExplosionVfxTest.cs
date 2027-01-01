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
    public async Task ExplosionCreatesSmokeAndSootAftermath()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
            SEntMan.System<ExplosionSystem>().QueueExplosion(
                map.MapCoords, "Default", 6f, 1f, 6f, null, addLog: false));

        await RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<SmokeCloudComponent>().Any(), Is.True);
            Assert.That(SEntMan.HasComponent<SootGridComponent>(map.Grid.Owner), Is.True);
        });
    }
}
