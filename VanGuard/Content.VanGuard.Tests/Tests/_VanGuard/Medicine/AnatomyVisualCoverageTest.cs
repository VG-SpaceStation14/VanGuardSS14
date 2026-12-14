#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._VanGuard.Medicine.Anatomy;
using Content.IntegrationTests.Fixtures;
using Content.Server.Clothing.Systems;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Verifies the client-side missing-limb coverage layers: they are added over clothing,
///     are removed after reattachment, and do not accumulate after a second amputation.
/// </summary>
[TestFixture]
[TestOf(typeof(SeveredLimbCoverageSystem))]
public sealed class AnatomyVisualCoverageTest : GameTest
{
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
            var anatomySystem = SEntMan.System<AnatomySystem>();
            Assert.That(anatomySystem.EnsureAnatomy(patient, out _), Is.True);
            Assert.That(anatomySystem.TryGetPart(patient, "ArmLeft", out arm), Is.True);
        });

        return (patient, arm);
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

    [Test]
    public async Task MissingLimbsAreMaskedAndCleanedUpAcrossRepeatedAmputations()
    {
        var (patient, arm) = await SpawnPatientNearPlayer();

        var baseLayerCount = 0;
        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            baseLayerCount = sprite.LayerData.Count;
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.False,
                "a healthy character must not be routed through the coverage render target");
        });

        await SeverArm(patient, arm);

        var layersAfterSever = 0;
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

            var restoreKeys = new[]
            {
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}Chest",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}Head",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RArm",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RLeg",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LLeg",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LFoot",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RFoot",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RHand",
            };

            var restoreIndices = new int[restoreKeys.Length];
            for (var i = 0; i < restoreKeys.Length; i++)
            {
                Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite), restoreKeys[i], out restoreIndices[i], false),
                    Is.True, $"a body restore layer for {restoreKeys[i]} must exist");
            }

            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LArm", out _, false), Is.False,
                "the severed arm must not be restored");
            Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LHand", out _, false), Is.False,
                "the severed hand must not be restored");

            var count = sprite.LayerData.Count;
            var coverageCount = 2 + restoreKeys.Length;
            Assert.That(Math.Min(armLayer, handLayer), Is.EqualTo(count - coverageCount),
                "eraser layers must sit directly underneath the body restore layers, above all clothing");
            Assert.That(restoreIndices, Is.EqualTo(Enumerable.Range(count - restoreKeys.Length, restoreKeys.Length)),
                "body restore layers must occupy the top of the sprite in their body order");
            Assert.That(count, Is.EqualTo(baseLayerCount + coverageCount),
                "coverage must add eraser and restore layers without removing clothing or body layers");
            layersAfterSever = count;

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

            Assert.That(sprite.LayerData.Count, Is.EqualTo(layersAfterSever),
                "re-severing must not accumulate stale eraser or appearance layers");
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((clientPatient, sprite),
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft", out _, false), Is.True);

            var clientArm = ToClientUid(arm);
            var armSprite = CComp<SpriteComponent>(clientArm);
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((clientArm, armSprite), "VGSeveredBase", out _, false),
                Is.True, "the severed limb appearance must be rebuilt after the second amputation");
        });

        await Server.WaitAssertion(() =>
        {
            var outfitSystem = SEntMan.System<OutfitSystem>();
            Assert.That(outfitSystem.SetOutfit(patient, "PrisonerGear"), Is.True,
                "the patient must be able to wear clothing over the missing limb");
        });
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var clientPatient = ToClientUid(patient);
            var sprite = CComp<SpriteComponent>(clientPatient);
            var spriteSystem = CEntMan.System<SpriteSystem>();

            Assert.That(sprite.LayerData.Count, Is.GreaterThan(layersAfterSever),
                "equipping clothing must add clothing layers rather than replace the body");

            var coverageKeys = new[]
            {
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft",
                $"{SeveredLimbCoverageSystem.EraserLayerPrefix}HandLeft",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}Chest",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}Head",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RArm",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RLeg",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LLeg",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LFoot",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RFoot",
                $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RHand",
            };

            var minCoverage = int.MaxValue;
            foreach (var key in coverageKeys)
            {
                Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite), key, out var index, false), Is.True,
                    $"coverage layer {key} must survive clothing updates");
                minCoverage = Math.Min(minCoverage, index);
            }

            Assert.That(minCoverage, Is.EqualTo(sprite.LayerData.Count - coverageKeys.Length),
                "coverage layers must stay above newly equipped clothing");
            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.True,
                "clothing updates must not drop the isolated coverage render target");
        });

        var coverageKeys = new[]
        {
            $"{SeveredLimbCoverageSystem.EraserLayerPrefix}ArmLeft",
            $"{SeveredLimbCoverageSystem.EraserLayerPrefix}HandLeft",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}Chest",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}Head",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RArm",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RLeg",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LLeg",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}LFoot",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RFoot",
            $"{SeveredLimbCoverageSystem.RestoreLayerPrefix}RHand",
        };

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

            foreach (var key in coverageKeys)
            {
                Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite), key, out _, false), Is.False,
                    $"side-facing views must not use coverage layer {key}");
            }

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
            var spriteSystem = CEntMan.System<SpriteSystem>();

            foreach (var key in coverageKeys)
            {
                Assert.That(spriteSystem.LayerMapTryGet((clientPatient, sprite), key, out _, false), Is.True,
                    $"front-facing views must restore coverage layer {key}");
            }

            Assert.That(spriteSystem.HasPostShader((clientPatient, sprite), SeveredLimbCoverageSystem.PostShaderId), Is.True,
                "front-facing views must restore the coverage render target");
        });
    }
}
