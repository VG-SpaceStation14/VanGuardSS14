#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions.Components;
using Content.Shared.Inventory;
using Content.Shared.Overlays;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Vision;

[TestFixture]
public sealed class NightVisionGearTest : GameTest
{
    [Test]
    public async Task NightVisionGogglesAreToggleableRelayGear()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new EntProtoId("ClothingEyesNightVision")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("ActionToggleNightVision")), Is.True);
        });

        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid goggles = default;

        await Server.WaitPost(() =>
        {
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            goggles = SSpawnAtPosition("ClothingEyesNightVision", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(human, goggles, "eyes", force: true), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<NightVisionComponent>(goggles, out var vision), Is.True);
            Assert.That(vision!.RelayOverlay, Is.True);
            Assert.That(vision.Action, Is.Not.Null);
            Assert.That(vision.ActionEntity, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<ActionsComponent>(human).Actions, Contains.Item(vision.ActionEntity));
        });

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(human, "eyes", force: true), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var vision = SEntMan.GetComponent<NightVisionComponent>(goggles);
            Assert.That(vision.ActionEntity, Is.Null);
        });
    }
}
