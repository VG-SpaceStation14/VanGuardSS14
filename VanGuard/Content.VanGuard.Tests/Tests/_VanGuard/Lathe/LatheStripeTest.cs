#nullable enable
using Content.Shared._VanGuard.Lathe;
using Content.Client.SprayPainter.UI;
using Content.Shared.Lathe;
using Content.Shared.SprayPainter;
using Content.Shared.SprayPainter.Components;
using Content.Shared.SprayPainter.Prototypes;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Content.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Localization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using Robust.Shared.IoC;

namespace Content.IntegrationTests.Tests._VanGuard.Lathe;

[TestFixture]
[NonParallelizable]
public sealed class LatheStripeTest : GameTest
{
    private static readonly EntProtoId MedicalAutolathe = "AutolatheMedical";
    private static readonly EntProtoId MedicalProtolathe = "ProtolatheMedical";
    private static readonly EntProtoId Autolathe = "Autolathe";
    private static readonly ProtoId<PaintableGroupPrototype> AutolatheGroup = "AutolatheStripe";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task PresetLatheSkinsHaveAStripe()
    {
        var map = await Pair.CreateTestMap();
        EntityUid autolathe = default;
        EntityUid protolathe = default;

        await Server.WaitPost(() =>
        {
            autolathe = SSpawnAtPosition(MedicalAutolathe, map.GridCoords);
            protolathe = SSpawnAtPosition(MedicalProtolathe, map.GridCoords);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<LatheStripePaintedComponent>(autolathe).Style, Is.EqualTo(MedicalAutolathe));
            Assert.That(SEntMan.GetComponent<LatheStripePaintedComponent>(protolathe).Style, Is.EqualTo(MedicalProtolathe));
            Assert.That(SEntMan.HasComponent<PaintableComponent>(autolathe), Is.True);
        });

        await Client.WaitAssertion(() =>
        {
            AssertStripe(autolathe, "AutolatheMedical");
            AssertStripe(protolathe, "ProtolatheMedical");
        });
    }

    [Test]
    public async Task PaintUiStringsAreLocalized()
    {
        var keys = new[]
        {
            "spray-painter-tab-category-lathes",
            "spray-painter-tab-group-autolathestripe",
            "spray-painter-tab-group-protolathestripe",
            "spray-painter-style-autolathestripe-basic",
            "spray-painter-style-autolathestripe-engineering",
            "spray-painter-style-autolathestripe-service",
            "spray-painter-style-autolathestripe-medical",
            "spray-painter-style-autolathestripe-cargo",
            "spray-painter-style-autolathestripe-science",
            "spray-painter-style-autolathestripe-security",
            "spray-painter-style-protolathestripe-basic",
            "spray-painter-style-protolathestripe-engineering",
            "spray-painter-style-protolathestripe-service",
            "spray-painter-style-protolathestripe-medical",
            "spray-painter-style-protolathestripe-cargo",
            "spray-painter-style-protolathestripe-science",
            "spray-painter-style-protolathestripe-security",
        };

        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            foreach (var key in keys)
            {
                Assert.That(loc.TryGetString(key, out var value), Is.True, $"missing server localization: {key}");
                Assert.That(value, Is.Not.EqualTo(key), $"untranslated server localization: {key}");
            }
        });

        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            foreach (var key in keys)
            {
                Assert.That(loc.TryGetString(key, out var value), Is.True, $"missing client localization: {key}");
                Assert.That(value, Is.Not.EqualTo(key), $"untranslated client localization: {key}");
            }
        });
    }

    [Test]
    public async Task SprayPainterStyleButtonsUseLocalizedText()
    {
        await Client.WaitAssertion(() =>
        {
            var group = new SprayPainterGroup();
            var data = new SpriteListData("AutolatheStripe", "basic", Autolathe, 0);
            var button = new ListContainerButton(data, 0);

            var list = group.FindControl<ListContainer>("StyleList");
            Assert.That(list, Is.Not.Null);
            list!.GenerateItem!(data, button);

            var label = FindLabel(button);
            Assert.That(label, Is.Not.Null);
            Assert.That(label!.Text, Is.Not.EqualTo("spray-painter-style-autolathestripe-basic"));
            Assert.That(label.Text, Is.EqualTo(Client.ResolveDependency<ILocalizationManager>().GetString("spray-painter-style-autolathestripe-basic")));
        });
    }

    private static Label? FindLabel(Control control)
    {
        if (control is Label label)
            return label;

        foreach (var child in control.Children)
        {
            if (FindLabel(child) is { } found)
                return found;
        }

        return null;
    }

    [Test]
    public async Task HyperconvectionLathesAreNotPaintable()
    {
        var map = await Pair.CreateTestMap();
        EntityUid autolathe = default;
        EntityUid protolathe = default;

        await Server.WaitPost(() =>
        {
            autolathe = SSpawnAtPosition("AutolatheHyperConvection", map.GridCoords);
            protolathe = SSpawnAtPosition("ProtolatheHyperConvection", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<PaintableComponent>(autolathe).Group, Is.Null);
            Assert.That(SEntMan.GetComponent<PaintableComponent>(protolathe).Group, Is.Null);
        });
    }

    [Test]
    public async Task PaintingSurvivesMapSaveAndLoad()
    {
        var map = await Pair.CreateTestMap();
        EntityUid lathe = default;
        var path = new ResPath("/Maps/Test/LatheStripePersistence.yml");
        MapId loadedMapId = default;

        await Server.WaitPost(() => lathe = SSpawnAtPosition(Autolathe, map.GridCoords));
        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var appearance = SEntMan.System<SharedAppearanceSystem>();
            appearance.SetData(lathe, PaintableVisuals.Prototype, MedicalAutolathe);

            var painted = new EntityPaintedEvent(null, EntityUid.Invalid, MedicalAutolathe, AutolatheGroup);
            SEntMan.EventBus.RaiseLocalEvent(lathe, ref painted);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            resources.UserData.CreateDir(path.Directory);

            var loader = SEntMan.System<MapLoaderSystem>();
            Assert.That(loader.TrySaveMap(map.MapId, path), Is.True);
            Assert.That(loader.TryLoadMap(path, out var loaded, out _), Is.True);
            loadedMapId = loaded!.Value.Comp.MapId;
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var found = false;
            var query = SEntMan.EntityQueryEnumerator<LatheStripePaintedComponent>();
            while (query.MoveNext(out var uid, out var painted))
            {
                if (SEntMan.GetComponent<TransformComponent>(uid).MapID == map.MapId)
                    continue;

                if (painted.Style != MedicalAutolathe)
                    continue;

                found = true;
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(uid).EntityName,
                    Is.EqualTo(IoCManager.Resolve<ILocalizationManager>().GetString("ent-AutolatheMedical")));
            }

            Assert.That(found, Is.True, "a painted lathe must keep its stripe after saving and loading a map");
        });

        await Server.WaitPost(() => SEntMan.System<SharedMapSystem>().DeleteMap(loadedMapId));
    }

    [Test]
    public async Task PaintingABaseLatheAppliesStripeAndName()
    {
        var map = await Pair.CreateTestMap();
        EntityUid lathe = default;

        await Server.WaitPost(() => lathe = SSpawnAtPosition(Autolathe, map.GridCoords));
        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var appearance = SEntMan.System<SharedAppearanceSystem>();
            appearance.SetData(lathe, PaintableVisuals.Prototype, MedicalAutolathe);

            var painted = new EntityPaintedEvent(null, EntityUid.Invalid, MedicalAutolathe, AutolatheGroup);
            SEntMan.EventBus.RaiseLocalEvent(lathe, ref painted);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var painted = SEntMan.GetComponent<LatheStripePaintedComponent>(lathe);
            Assert.That(painted.Style, Is.EqualTo(MedicalAutolathe));
            Assert.That(painted.CustomName, Is.False);
            var expectedName = IoCManager.Resolve<ILocalizationManager>().GetString("ent-AutolatheMedical");
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(lathe).EntityName, Is.EqualTo(expectedName));
        });

        await Client.WaitAssertion(() => AssertStripe(lathe, "AutolatheMedical"));
    }

    [Test]
    public async Task PaintingDoesNotOverwriteAManualName()
    {
        var map = await Pair.CreateTestMap();
        EntityUid lathe = default;

        await Server.WaitPost(() =>
        {
            lathe = SSpawnAtPosition(Autolathe, map.GridCoords);
            SEntMan.System<MetaDataSystem>().SetEntityName(lathe, "My Autolathe");
        });

        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var appearance = SEntMan.System<SharedAppearanceSystem>();
            appearance.SetData(lathe, PaintableVisuals.Prototype, MedicalAutolathe);

            var painted = new EntityPaintedEvent(null, EntityUid.Invalid, MedicalAutolathe, AutolatheGroup);
            SEntMan.EventBus.RaiseLocalEvent(lathe, ref painted);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var painted = SEntMan.GetComponent<LatheStripePaintedComponent>(lathe);
            Assert.That(painted.CustomName, Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(lathe).EntityName, Is.EqualTo("My Autolathe"));
        });

        await Server.WaitPost(() =>
        {
            var basic = new EntityPaintedEvent(null, EntityUid.Invalid, Autolathe, AutolatheGroup);
            SEntMan.EventBus.RaiseLocalEvent(lathe, ref basic);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(lathe).EntityName, Is.EqualTo("My Autolathe"));
            Assert.That(SEntMan.GetComponent<LatheStripePaintedComponent>(lathe).Style, Is.Null);
        });
    }

    private void AssertStripe(EntityUid lathe, string styleId)
    {
        var clientLathe = ToClientUid(lathe);
        var sprite = CEntMan.GetComponent<SpriteComponent>(clientLathe);
        Assert.That(sprite.LayerMapTryGet("stripe", out var layer, false), Is.True);

        var style = SProtoMan.Index<EntityPrototype>(styleId);
        Assert.That(style.TryComp<LatheStripeSkinComponent>(out var skin, SEntMan.ComponentFactory), Is.True);
        Assert.That(skin, Is.Not.Null);
        Assert.That(sprite[layer].Visible, Is.True);
        Assert.That(sprite[layer].Color, Is.EqualTo(skin!.Color));
    }
}
