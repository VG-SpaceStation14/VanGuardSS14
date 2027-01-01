#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Vision;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Vision;

[TestFixture]
public sealed class ThermalVisionTest : GameTest
{
    private static readonly ProtoId<ShaderPrototype> ThermalShader = "ThermalVisionScreenShader";
    private static readonly ProtoId<ShaderPrototype> ThermalHalfAlphaShader = "ThermalVisionScreenShaderHalfAlpha";
    private static readonly ProtoId<ShaderPrototype> BrightnessShader = "BrightnessShader";

    [Test]
    public async Task ThermalVisionShadersAndActionExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(ThermalShader), Is.True);
            Assert.That(prototypes.HasIndex(ThermalHalfAlphaShader), Is.True);
            Assert.That(prototypes.HasIndex(BrightnessShader), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("ActionToggleThermal")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("EffectThermalVision")), Is.True);
        });
    }

    [Test]
    public async Task ThermalCapableMobsReceiveThermalVision()
    {
        var map = await Pair.CreateTestMap();
        EntityUid xeno = default;
        EntityUid dragon = default;
        EntityUid ratKing = default;
        EntityUid revenant = default;

        await Server.WaitPost(() =>
        {
            xeno = SSpawnAtPosition("MobXeno", map.GridCoords);
            dragon = SSpawnAtPosition("MobDragon", map.GridCoords);
            ratKing = SSpawnAtPosition("MobRatKing", map.GridCoords);
            revenant = SSpawnAtPosition("MobRevenant", map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            foreach (var uid in new[] { xeno, dragon, ratKing, revenant })
            {
                Assert.That(SEntMan.HasComponent<ThermalVisionComponent>(uid), Is.True);
                var thermal = SEntMan.GetComponent<ThermalVisionComponent>(uid);
                Assert.That(thermal.ActionEntity, Is.Not.Null);
                Assert.That(thermal.Active, Is.False);
            }

            var revenantThermal = SEntMan.GetComponent<ThermalVisionComponent>(revenant);
            Assert.That(revenantThermal.EffectPrototype.Id, Is.EqualTo("EffectThermalVisionRevenant"));
        });
    }
}
