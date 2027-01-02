#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Vision;
using Content.Shared.Overlays;
using Content.Shared.Inventory;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class VisionPresentationTest : GameTest
{
    [Test]
    public async Task FutureVisionShadersEffectsAndGearExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("FutureNightVision")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("FutureThermalVisionScreenShader")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("EffectNightVision")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("EffectNightVisionDevice")), Is.True);
        });

        var map = await Pair.CreateTestMap();
        EntityUid nvg = default;
        EntityUid thermal = default;
        await Server.WaitPost(() =>
        {
            nvg = SSpawnAtPosition("ClothingEyesNightVision", map.GridCoords);
            thermal = SSpawnAtPosition("ClothingEyesGlassesThermal", map.GridCoords);
        });
        EntityUid human = default;
        EntityUid vulp = default;
        await Server.WaitPost(() =>
        {
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            vulp = SSpawnAtPosition("MobVulpkanin", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(human, thermal, "eyes", force: true), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(nvg).EffectPrototype, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(nvg).SoundOn, Is.Not.Null);
            Assert.That(SEntMan.HasComponent<ThermalVisionGearComponent>(thermal), Is.True);
            Assert.That(SEntMan.HasComponent<ThermalVisionComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(vulp).EffectPrototype, Is.Not.Null);
        });

        await Server.WaitPost(() =>
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(human, "eyes", force: true), Is.True));
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<ThermalVisionComponent>(human), Is.False));
    }
}
