#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.VFX;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class GlitchEffectTest : GameTest
{
    [Test]
    public async Task GlitchShaderAndSiliconTriggersExist()
    {
        await Client.WaitAssertion(() =>
            Assert.That(Client.ResolveDependency<IPrototypeManager>()
                .HasIndex(new ProtoId<ShaderPrototype>("GlitchingEffect")), Is.True));

        var map = await Pair.CreateTestMap();
        EntityUid borg = default;
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            borg = SSpawnAtPosition("BorgChassisGeneric", map.GridCoords);
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<GlitchOnEMPComponent>(borg), Is.True);
            Assert.That(SEntMan.HasComponent<GlitchOnIonStormComponent>(ipc), Is.True);
        });
    }
}
