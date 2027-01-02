#nullable enable
using System.Linq;
using Content.Client.Overlays;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Contraband;
using Content.Shared.Inventory;
using Content.Shared._VanGuard.Clothing.ModularHud.Components;
using Content.Shared.Overlays;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Clothing;

[TestFixture]
public sealed class ModularHudTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false };

    [Test]
    public async Task StandardHudsLoadPrefilledModules()
    {
        var map = await Pair.CreateTestMap();
        EntityUid medical = default;
        EntityUid security = default;
        EntityUid diagnostic = default;
        EntityUid command = default;

        await Server.WaitPost(() =>
        {
            medical = SSpawnAtPosition("ClothingEyesHudMedical", map.GridCoords);
            security = SSpawnAtPosition("ClothingEyesHudSecurity", map.GridCoords);
            diagnostic = SSpawnAtPosition("ClothingEyesHudDiagnostic", map.GridCoords);
            command = SSpawnAtPosition("ClothingEyesHudCommand", map.GridCoords);
        });
        await RunTicksSync(2);

        NetEntity medicalNet = default;
        await Server.WaitPost(() => medicalNet = SEntMan.GetNetEntity(medical));
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(medicalNet, out var clientMedical), Is.True);
            Assert.That(CEntMan.HasComponent<ModularHudVisualsComponent>(clientMedical!.Value), Is.True,
                "the modular frame visuals component must reach the client");
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientMedical.Value);
            Assert.That(sprite.LayerData.Any(layer => layer.State.Name == "icon-lens"), Is.True,
                "the frame must expose the modular lens layer");
        });

        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();

            foreach (var hud in new[] { medical, security, diagnostic, command })
            {
                Assert.That(SEntMan.HasComponent<ModularHudComponent>(hud), Is.True,
                    "standard HUDs must be modular frames");
                Assert.That(SEntMan.HasComponent<ModularHudVisualsComponent>(hud), Is.True);
            }

            AssertModuleCount(containers, medical, 1, "HudModuleShowMedicalIcons");
            AssertModuleCount(containers, security, 4, "HudModuleShowContrabandDetails");
            AssertModuleCount(containers, diagnostic, 1, "HudModuleShowInorganicHealthBars");
            AssertModuleCount(containers, command, 1, "HudModuleShowJobIcons");

            Assert.That(SEntMan.HasComponent<ShowHealthIconsComponent>(FirstModule(containers, medical)), Is.True);
            Assert.That(SEntMan.HasComponent<ShowContrabandDetailsComponent>(FirstModule(containers, security)), Is.False,
                "the security HUD's contraband detector must be the corresponding module, not a direct HUD component");
        });
    }


    [Test]
    public async Task EquippedMedicalHudRelaysModuleEffectsToClient()
    {
        await RunTicksSync(15);

        EntityUid hud = default;
        NetEntity hudNet = default;
        EntityUid player = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession, Is.Not.Null);
            Assert.That(ServerSession!.AttachedEntity, Is.Not.Null);
            player = ServerSession.AttachedEntity!.Value;
        });
        await Server.WaitPost(() =>
        {
            hud = SSpawnAtPosition("ClothingEyesHudMedical", SEntMan.GetComponent<TransformComponent>(player).Coordinates);
            hudNet = SEntMan.GetNetEntity(hud);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(player, hud, "eyes", force: true), Is.True);
        });
        await RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(hudNet, out var clientHud), Is.True);
            var hudComp = CEntMan.GetComponent<ModularHudComponent>(clientHud!.Value);
            Assert.That(hudComp.ModuleContainer, Is.Not.Null, "the HUD module container must exist on the client");
            Assert.That(hudComp.ModuleContainer!.ContainedEntities.Count, Is.EqualTo(1),
                "the prefilled module must be present in the client container");

            var moduleOnClient = false;
            var query = CEntMan.EntityQueryEnumerator<ShowHealthBarsComponent>();
            while (query.MoveNext(out _, out _))
            {
                moduleOnClient = true;
                break;
            }

            Assert.That(moduleOnClient, Is.True, "the prefilled health-bar module component must exist on the client");
            Assert.That(CEntMan.System<ShowHealthBarsSystem>().IsActive, Is.True,
                "the prefilled medical module must activate the health-bar HUD for the wearer");
        });

        await Server.WaitPost(() => Assert.That(
            SEntMan.System<InventorySystem>().TryUnequip(player, "eyes", force: true), Is.True));
        await RunTicksSync(20);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.System<ShowHealthBarsSystem>().IsActive, Is.False,
                "removing the HUD must deactivate its module effects"));
    }

    private void AssertModuleCount(
        SharedContainerSystem containers,
        EntityUid hud,
        int expected,
        string expectedModule)
    {
        Assert.That(containers.TryGetContainer(hud, "modular-hud-modules", out var container), Is.True);
        Assert.That(container!.ContainedEntities.Count, Is.EqualTo(expected));
        Assert.That(container.ContainedEntities.Any(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == expectedModule), Is.True);
    }

    private static EntityUid FirstModule(SharedContainerSystem containers, EntityUid hud)
    {
        Assert.That(containers.TryGetContainer(hud, "modular-hud-modules", out var container), Is.True);
        return container!.ContainedEntities.First();
    }
}
