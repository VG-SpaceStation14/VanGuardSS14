#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Inventory;
using Content.Client._VanGuard.Medicine.Anatomy;
using Content.IntegrationTests.Fixtures;
using Content.Server.Clothing.Systems;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Verifies the client-side missing-limb coverage layers:
///     only jumpsuits, jacket/coat outerwear, gloves and shoes are cut; neck/back/headwear,
///     pressure suits, no-sleeve outerwear and body layers are preserved; coverage is removed
///     after reattachment and never accumulates.
/// </summary>
[TestFixture]
[TestOf(typeof(SeveredLimbCoverageSystem))]
public sealed class AnatomyVisualCoverageTest : GameTest
{
    private static readonly string[] TargetSlots = ["jumpsuit", "outerClothing", "gloves", "shoes"];
    private static readonly string[] BodyOnlyTargetSlots = ["jumpsuit", "shoes"];

    private static readonly string[] RequiredBodyRestores =
    [
        "Chest",
        "Head",
        "RArm",
        "RLeg",
        "LLeg",
        "LFoot",
        "RFoot",
        "RHand",
    ];

    private static readonly string[] MissingLimbRestores = ["LArm", "LHand"];

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
    };

    private async Task<(EntityUid Patient, EntityUid Arm)> SpawnPatientNearPlayer()
    {
        await CreateTestMap();
        EntityUid patient = default;
        EntityUid arm = default;

        await Server.WaitPost(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            var coords = SComp<TransformComponent>(player).Coordinates.Offset(new Vector2(1f, 0f));
            patient = SSpawnAtPosition("MobHuman", coords);
            SEntMan.System<SharedTransformSystem>().SetWorldRotation(patient, Direction.South.ToAngle());
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            SEntMan.DisableEnvironmentalDamage(patient);
            var anatomySystem = SEntMan.System<AnatomySystem>();
            Assert.That(anatomySystem.EnsureAnatomy(patient, out _), Is.True);
            Assert.That(anatomySystem.TryGetPart(patient, "ArmLeft", out arm), Is.True);
        });

        return (patient, arm);
    }

    private async Task EquipOutfit(EntityUid patient, string outfit)
    {
        await Server.WaitAssertion(() =>
        {
            var outfitSystem = SEntMan.System<OutfitSystem>();
            Assert.That(outfitSystem.SetOutfit(patient, outfit), Is.True,
                $"{outfit} must be able to dress the patient");
        });
        await RunTicksSync(10);
    }

    private async Task EquipItem(EntityUid patient, string prototype, string slot)
    {
        await Server.WaitAssertion(() =>
        {
            var item = SSpawn(prototype);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(patient, item, slot, force: true), Is.True,
                $"{prototype} must equip in {slot}");
        });
        await RunTicksSync(10);
    }

    private async Task SeverArm(EntityUid patient, EntityUid arm)
    {
        await Server.WaitAssertion(() =>
        {
            var anatomySystem = SEntMan.System<AnatomySystem>();
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(patient);
            Assert.That(anatomySystem.SeverPart(patient, arm, anatomy,
                SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);
        });
        await RunTicksSync(10);
    }

    private async Task ReattachArm(EntityUid patient, EntityUid arm)
    {
        await Server.WaitAssertion(() =>
        {
            var anatomySystem = SEntMan.System<AnatomySystem>();
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(patient);
            Assert.That(anatomySystem.AttachPart(patient, arm, anatomy,
                SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);
        });
        await RunTicksSync(10);
    }

    private List<(string Key, int Index, bool Drawable)> GetSlotVisualLayers(EntityUid clientPatient, string slot)
    {
        var result = new List<(string, int, bool)>();
        var slots = CComp<InventorySlotsComponent>(clientPatient);
        if (!slots.VisualLayerKeys.TryGetValue(slot, out var keys))
            return result;

        var sprite = CComp<SpriteComponent>(clientPatient);
        var spriteSystem = CEntMan.System<SpriteSystem>();
        foreach (var key in keys)
        {
            if (!spriteSystem.LayerMapTryGet((clientPatient, sprite), key, out var index, false))
                continue;

            var layer = sprite.LayerData[index];
            result.Add((key, index, layer.Visible && !layer.Blank && layer.CopyToShaderParameters == null));
        }

        return result;
    }

    private int GetTargetMax(EntityUid clientPatient, string[] targetSlots)
    {
        var indices = targetSlots
            .SelectMany(slot => GetSlotVisualLayers(clientPatient, slot))
            .Select(layer => layer.Index)
            .ToList();

        Assert.That(indices, Is.Not.Empty, "at least one targeted clothing layer must exist");
        return indices.Max();
    }

    private void AssertTargetLayersBelow(EntityUid clientPatient, string[] targetSlots, int minEraser)
    {
        var sprite = CComp<SpriteComponent>(clientPatient);
        var spriteSystem = CEntMan.System<SpriteSystem>();

        foreach (var slot in targetSlots)
        {
            var layers = GetSlotVisualLayers(clientPatient, slot);
            Assert.That(layers, Is.Not.Empty, $"target slot {slot} must have visual layers");

            foreach (var (key, index, _) in layers)
            {
                Assert.That(index, Is.LessThan(minEraser),
                    $"{slot}/{key} must sit below the missing-limb eraser");
                Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                        $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}{key}", out _, false), Is.False,
                    $"{slot}/{key} is target clothing and must not be restored");
            }
        }
    }

    private void AssertNonTargetLayersBelowAreRestored(EntityUid clientPatient, string[] targetSlots, int minEraser)
    {
        var slots = CComp<InventorySlotsComponent>(clientPatient);
        var sprite = CComp<SpriteComponent>(clientPatient);
        var spriteSystem = CEntMan.System<SpriteSystem>();

        foreach (var (slot, keys) in slots.VisualLayerKeys)
        {
            if (targetSlots.Contains(slot))
                continue;

            foreach (var key in keys)
            {
                if (!spriteSystem.LayerMapTryGet((clientPatient, sprite), key, out var index, false)
                    || index >= minEraser)
                    continue;

                var layer = sprite.LayerData[index];
                if (layer.Blank || !layer.Visible || layer.CopyToShaderParameters != null)
                    continue;

                Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                        $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}{key}", out _, false), Is.True,
                    $"non-target layer {slot}/{key} below the eraser must be restored");
            }
        }
    }

    private void AssertSlotLayersAbove(EntityUid clientPatient, string[] slots, int maxEraser)
    {
        foreach (var slot in slots)
        {
            var layers = GetSlotVisualLayers(clientPatient, slot);
            if (layers.Count == 0)
                continue;

            foreach (var (key, index, _) in layers)
            {
                Assert.That(index, Is.GreaterThan(maxEraser),
                    $"{slot}/{key} must survive above the missing-limb eraser");
            }
        }
    }

    private void AssertBodyRestoreLayers(EntityUid clientPatient)
    {
        var sprite = CComp<SpriteComponent>(clientPatient);
        var spriteSystem = CEntMan.System<SpriteSystem>();

        foreach (var bodyLayer in RequiredBodyRestores)
        {
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                    $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}{bodyLayer}", out _, false), Is.True,
                $"a body restore layer for {bodyLayer} must exist");
        }

        foreach (var bodyLayer in MissingLimbRestores)
        {
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                    $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}{bodyLayer}", out _, false), Is.False,
                $"the severed body layer {bodyLayer} must not be restored");
        }
    }

    private int CountCoverageLayers(EntityUid clientPatient)
    {
        return CComp<SpriteComponent>(clientPatient).LayerData.Count(layer =>
            layer.ShaderPrototype?.Id is "VGBodyPartEraser" or "VGBodyPartRestore");
    }

    private int CountEraserLayers(EntityUid clientPatient)
    {
        return CComp<SpriteComponent>(clientPatient).LayerData.Count(layer =>
            layer.ShaderPrototype?.Id == "VGBodyPartEraser");
    }

    [Test]
    public async Task TargetedClothingIsCutWhileNeckwearAndBodyLayersSurviveAndCleanUp()
    {
        var (patient, arm) = await SpawnPatientNearPlayer();
        await EquipOutfit(patient, "VisitorCMO");

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(CountCoverageLayers(clientPatient), Is.EqualTo(0),
                "a healthy character must not have coverage layers");
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.False,
                "a healthy character must not be routed through the coverage render target");
        });

        await SeverArm(patient, arm);

        var coverageAfterSever = 0;
        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(CComp<MedicalAnatomyComponent>(clientPatient).SeveredVisuals.ContainsKey("ArmLeft"), Is.True,
                "the missing limb sprite data must reach the client");
            Assert.That(CComp<MedicalAnatomyComponent>(clientPatient).SeveredVisuals.ContainsKey("HandLeft"), Is.True);

            var armKey = $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft";
            var handKey = $"{SeveredLimbCoverageSystem.EraserLayerPrefix}HandLeft";
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite), armKey, out var armLayer, false), Is.True,
                "an eraser layer for the missing arm must exist");
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite), handKey, out var handLayer, false), Is.True,
                "an eraser layer for the missing hand must exist");
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.True,
                "the isolated render-target pass must be enabled");

            var minEraser = Math.Min(armLayer, handLayer);
            var maxEraser = Math.Max(armLayer, handLayer);
            Assert.That(minEraser, Is.EqualTo(GetTargetMax(clientPatient, TargetSlots) + 1),
                "erasers must sit immediately above the highest targeted clothing layer");
            Assert.That(CountEraserLayers(clientPatient), Is.EqualTo(2),
                "one eraser per severed visual must exist");

            AssertTargetLayersBelow(clientPatient, TargetSlots, minEraser);
            AssertNonTargetLayersBelowAreRestored(clientPatient, TargetSlots, minEraser);
            AssertBodyRestoreLayers(clientPatient);
            AssertSlotLayersAbove(clientPatient, ["neck", "head", "back", "belt", "id"], maxEraser);

            coverageAfterSever = CountCoverageLayers(clientPatient);
            Assert.That(coverageAfterSever, Is.GreaterThan(2),
                "coverage must include the non-target body/layer restoration copies");

            var clientArm = ToClientUid(arm);
            var armSprite = CComp<SpriteComponent>(clientArm);
            Assert.That(spriteSystem.LayerMapTryGet((clientArm, armSprite), "VGSeveredBase", out _, false), Is.True,
                "the severed limb item must have its appearance applied");
        });

        await ReattachArm(patient, arm);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(CComp<MedicalAnatomyComponent>(clientPatient).SeveredVisuals.Count, Is.EqualTo(0));
            Assert.That(CountCoverageLayers(clientPatient), Is.EqualTo(0),
                "all eraser and restore layers must be removed once the limb is attached");
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft", out _, false), Is.False,
                "eraser layers must be removed once the limb is attached");
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.False,
                "the isolated render-target pass must be removed when no limb is missing");

            var clientArm = ToClientUid(arm);
            var armSprite = CComp<SpriteComponent>(clientArm);
            Assert.That(spriteSystem.LayerMapTryGet((clientArm, armSprite), "VGSeveredBase", out _, false), Is.False,
                "reattaching must remove the severed-limb appearance layers from the limb item");
        });

        await SeverArm(patient, arm);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);

            Assert.That(CountCoverageLayers(clientPatient), Is.EqualTo(coverageAfterSever),
                "re-severing must not accumulate stale eraser or appearance layers");
            Assert.That(CountEraserLayers(clientPatient), Is.EqualTo(2));
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft", out _, false), Is.True);

            var clientArm = ToClientUid(arm);
            var armSprite = CComp<SpriteComponent>(clientArm);
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((clientArm, armSprite), "VGSeveredBase", out _, false),
                Is.True, "the severed limb appearance must be rebuilt after the second amputation");
        });

        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetWorldRotation(patient, Direction.East.ToAngle());
        });
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(CountCoverageLayers(clientPatient), Is.EqualTo(0),
                "side-facing views must not use any coverage layer");
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.False,
                "side-facing views must not use the isolated coverage render target");
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite), HumanoidVisualLayers.Chest, out _, false), Is.True,
                "side-facing views must keep the body layers");
        });

        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetWorldRotation(patient, Direction.South.ToAngle());
        });
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);

            Assert.That(CountCoverageLayers(clientPatient), Is.EqualTo(coverageAfterSever),
                "front-facing views must restore the same coverage layers");
            Assert.That(CountEraserLayers(clientPatient), Is.EqualTo(2));
            Assert.That(CEntMan.System<SpriteSystem>().HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.True,
                "front-facing views must restore the coverage render target");
        });
    }

    [Test]
    public async Task MaskRequiresTargetClothing()
    {
        var (patient, arm) = await SpawnPatientNearPlayer();
        await SeverArm(patient, arm);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(CountCoverageLayers(clientPatient), Is.EqualTo(0),
                "an undressed character must not gain a clothing mask");
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft", out _, false), Is.False,
                "no eraser may exist without target clothing");
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.False,
                "no coverage render target may exist without target clothing");
        });

        await EquipOutfit(patient, "PrisonerGear");

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(CountCoverageLayers(clientPatient), Is.GreaterThan(2),
                "equipping target clothing must create the mask");
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.True,
                "equipping target clothing must enable the coverage render target");
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft", out var armLayer, false), Is.True);

            AssertTargetLayersBelow(clientPatient, BodyOnlyTargetSlots, armLayer);
            AssertNonTargetLayersBelowAreRestored(clientPatient, BodyOnlyTargetSlots, armLayer);
            AssertBodyRestoreLayers(clientPatient);
        });
    }

    [Test]
    public async Task HardsuitIsNotCutByMissingLimbMask()
    {
        var (patient, arm) = await SpawnPatientNearPlayer();
        await EquipOutfit(patient, "PrisonerGear");
        await EquipItem(patient, "ClothingHandsGlovesLatex", "gloves");
        await EquipItem(patient, "ClothingOuterHardsuitAtmos", "outerClothing");
        await EquipItem(patient, "ClothingCloakCmo", "neck");
        await SeverArm(patient, arm);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft", out var armLayer, false), Is.True);
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.True);

            AssertTargetLayersBelow(clientPatient, ["jumpsuit", "gloves", "shoes"], armLayer);
            AssertBodyRestoreLayers(clientPatient);

            var hardsuitLayers = GetSlotVisualLayers(clientPatient, "outerClothing");
            Assert.That(hardsuitLayers, Is.Not.Empty, "the hardsuit must have outer-clothing visual layers");
            AssertSlotLayersAbove(clientPatient, ["outerClothing", "neck"], armLayer);
        });
    }

    [Test]
    public async Task NoSleeveOuterwearIsNotCutByMissingLimbMask()
    {
        var (patient, arm) = await SpawnPatientNearPlayer();
        await EquipOutfit(patient, "PrisonerGear");
        await EquipItem(patient, "ClothingHandsGlovesLatex", "gloves");
        await EquipItem(patient, "ClothingOuterVestHazard", "outerClothing");
        await EquipItem(patient, "ClothingCloakCmo", "neck");
        await SeverArm(patient, arm);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft", out var armLayer, false), Is.True);
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.True);

            AssertTargetLayersBelow(clientPatient, ["jumpsuit", "gloves", "shoes"], armLayer);
            AssertBodyRestoreLayers(clientPatient);

            var vestLayers = GetSlotVisualLayers(clientPatient, "outerClothing");
            Assert.That(vestLayers, Is.Not.Empty, "the hazard vest must have outer-clothing visual layers");
            AssertSlotLayersAbove(clientPatient, ["outerClothing", "neck"], armLayer);
        });
    }
}
