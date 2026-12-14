#nullable enable
using System.Numerics;
using Content.Client._VanGuard.Medicine.Anatomy;
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Anatomy;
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

            var count = sprite.LayerData.Count;
            Assert.That(Math.Min(armLayer, handLayer), Is.EqualTo(count - 2),
                "both eraser layers must be above every clothing and body layer");
            Assert.That(count, Is.EqualTo(baseLayerCount + 2),
                "coverage must add eraser layers without removing clothing or body layers");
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
    }
}
