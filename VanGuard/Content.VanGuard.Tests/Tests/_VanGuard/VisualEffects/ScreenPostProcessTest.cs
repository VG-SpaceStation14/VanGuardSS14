#nullable enable
using System.Linq;
using Content.Client._VanGuard.Light;
using Content.Client._VanGuard.Overlays;
using Content.Client.Ghost;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.Light.ColorGrading;
using Content.Shared._VanGuard.Light.Flicker;
using Content.Shared.AlertLevel;
using Content.Shared.Maps;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.VisualEffects;

[TestFixture]
public sealed class ScreenPostProcessTest : GameTest
{
    private static readonly ProtoId<ShaderPrototype> ScreenPostProcess = "ScreenPostProcess";
    private static readonly ProtoId<ShaderPrototype> BloomExtract = "BloomExtract";
    private static readonly ProtoId<ShaderPrototype> GiEmissionExtract = "GiEmissionExtract";
    private static readonly ProtoId<ShaderPrototype> GiAlbedoExtract = "GiAlbedoExtract";
    private static readonly ProtoId<ShaderPrototype> GiClear = "GiClear";
    private static readonly ProtoId<ShaderPrototype> GiCopy = "GiCopy";
    private static readonly ProtoId<ShaderPrototype> HeatBlob = "HeatBlob";
    private static readonly ProtoId<ShaderPrototype> WetMask = "WetMask";
    private static readonly ProtoId<ShaderPrototype> WetCover = "WetCover";
    private static readonly ProtoId<ShaderPrototype> LightTonemapCopy = "LightTonemapCopy";
    private static readonly ProtoId<ShaderPrototype> LightTonemap = "LightTonemap";
    private static readonly ProtoId<ShaderPrototype> GiSeed = "GiSeed";
    private static readonly ProtoId<ShaderPrototype> GiJumpFlood = "GiJumpFlood";
    private static readonly ProtoId<ShaderPrototype> GiTrace = "GiTrace";
    private static readonly ProtoId<ShaderPrototype> GiComposite = "GiComposite";
    private static readonly ProtoId<ShaderPrototype> GiDebug = "GiDebug";
    private static readonly ProtoId<ShaderPrototype> GiEmissionSeed = "GiEmissionSeed";
    private static readonly ProtoId<ShaderPrototype> BasePostProcess = "BasePostProcess";
    private static readonly ProtoId<ShaderPrototype> HalfBright = "HalfBright";
    private static readonly ProtoId<ContentTileDefinition> GlassTile = "FloorGlass";
    private static readonly ProtoId<ContentTileDefinition> MarbleTile = "FloorWhiteMarble";
    private static readonly ProtoId<LightFlickerPrototype> AgedFlicker = "Aged";
    private static readonly ProtoId<LightFlickerPrototype> SickFlicker = "Sick";
    private static readonly ProtoId<LightFlickerPrototype> SparkingFlicker = "Sparking";
    private static readonly EntProtoId PoweredLightEmpty = "PoweredlightEmpty";
    private static readonly EntProtoId BaseLightbulb = "LightBulb";
    private static readonly EntProtoId BaseApc = "BaseAPC";
    private static readonly EntProtoId NightShiftEvent = "NightShift";
    private static readonly ProtoId<AlertLevelPrototype> DeltaAlert = "DeltaNuke";
    private static readonly ProtoId<AlertLevelPrototype> EpsilonAlert = "Epsilon";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
    };

    [Test]
    public async Task OverlaysAndStarLightShadersAreRegistered()
    {
        await Client.WaitAssertion(() =>
        {
            var overlays = Client.ResolveDependency<IOverlayManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();

            Assert.That(overlays.HasOverlay<ScreenPostProcessOverlay>(), Is.True);
            Assert.That(overlays.HasOverlay<LightTonemapOverlay>(), Is.True);
            Assert.That(overlays.HasOverlay<GlobalIlluminationOverlay>(), Is.True);
            Assert.That(overlays.HasOverlay<CP14BasePostProcessOverlay>(), Is.True);

            Assert.That(prototypes.HasIndex(ScreenPostProcess), Is.True);
            Assert.That(prototypes.HasIndex(BloomExtract), Is.True);
            Assert.That(prototypes.HasIndex(GiEmissionExtract), Is.True);
            Assert.That(prototypes.HasIndex(GiAlbedoExtract), Is.True);
            Assert.That(prototypes.HasIndex(GiClear), Is.True);
            Assert.That(prototypes.HasIndex(GiCopy), Is.True);
            Assert.That(prototypes.HasIndex(HeatBlob), Is.True);
            Assert.That(prototypes.HasIndex(WetMask), Is.True);
            Assert.That(prototypes.HasIndex(WetCover), Is.True);
            Assert.That(prototypes.HasIndex(LightTonemapCopy), Is.True);
            Assert.That(prototypes.HasIndex(LightTonemap), Is.True);
            Assert.That(prototypes.HasIndex(GiSeed), Is.True);
            Assert.That(prototypes.HasIndex(GiJumpFlood), Is.True);
            Assert.That(prototypes.HasIndex(GiTrace), Is.True);
            Assert.That(prototypes.HasIndex(GiComposite), Is.True);
            Assert.That(prototypes.HasIndex(GiDebug), Is.True);
            Assert.That(prototypes.HasIndex(GiEmissionSeed), Is.True);
            Assert.That(prototypes.HasIndex(BasePostProcess), Is.True);
            Assert.That(prototypes.HasIndex(HalfBright), Is.True);
        });
    }

    [Test]
    public async Task OldScreenCompositeOverlayIsAbsent()
    {
        await Client.WaitAssertion(() =>
        {
            var overlays = Client.ResolveDependency<IOverlayManager>();
            Assert.That(overlays.AllOverlays.Any(x => x.GetType().Name.Contains("ScreenComposite")), Is.False);
        });
    }

    [Test]
    public async Task LightTonemapOverlayFollowsCvars()
    {
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var overlays = Client.ResolveDependency<IOverlayManager>();

            cfg.SetCVar(StarlightCCVars.LightTonemap, false);
            cfg.SetCVar(StarlightCCVars.LightBoost, 1f);
            Assert.That(overlays.HasOverlay<LightTonemapOverlay>(), Is.False);

            cfg.SetCVar(StarlightCCVars.LightBoost, 1.2f);
            Assert.That(overlays.HasOverlay<LightTonemapOverlay>(), Is.True);

            cfg.SetCVar(StarlightCCVars.LightBoost, 1f);
            cfg.SetCVar(StarlightCCVars.LightTonemap, true);
            Assert.That(overlays.HasOverlay<LightTonemapOverlay>(), Is.True);
        });
    }

    [Test]
    public async Task VisualTilePropertiesAreLoaded()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.TryIndex(GlassTile, out var glass), Is.True);
            Assert.That(glass!.ShowsSpace, Is.True);
            Assert.That(prototypes.TryIndex(MarbleTile, out var marble), Is.True);
            Assert.That(marble!.Shine, Is.EqualTo(0.8f).Within(0.001f));
        });
    }

    [Test]
    public async Task GlobalIlluminationOverlayFollowsCvar()
    {
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var overlays = Client.ResolveDependency<IOverlayManager>();

            cfg.SetCVar(StarlightCCVars.GlobalIllumination, false);
            Assert.That(overlays.HasOverlay<GlobalIlluminationOverlay>(), Is.False);

            cfg.SetCVar(StarlightCCVars.GlobalIllumination, true);
            Assert.That(overlays.HasOverlay<GlobalIlluminationOverlay>(), Is.True);
            Assert.That(overlays.HasOverlay<CP14BasePostProcessOverlay>(), Is.True);
        });
    }

    [Test]
    public async Task HalfBrightOverlayLifecycle()
    {
        await Client.WaitAssertion(() =>
        {
            var overlays = Client.ResolveDependency<IOverlayManager>();
            var ghosts = Client.ResolveDependency<IEntitySystemManager>().GetEntitySystem<GhostSystem>();

            ghosts.SetHalfBright(true);
            Assert.That(overlays.HasOverlay<HalfBrightOverlay>(), Is.True);

            ghosts.SetHalfBright(false);
            Assert.That(overlays.HasOverlay<HalfBrightOverlay>(), Is.False);
        });
    }

    [Test]
    public async Task LightFlickerPrototypesAndComponentsAreLoaded()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(AgedFlicker), Is.True);
            Assert.That(prototypes.HasIndex(SickFlicker), Is.True);
            Assert.That(prototypes.HasIndex(SparkingFlicker), Is.True);
            Assert.That(prototypes.TryIndex(PoweredLightEmpty, out var poweredLight), Is.True);
            Assert.That(poweredLight!.Components.ContainsKey("LightFlicker"), Is.True);
            Assert.That(poweredLight.Components.ContainsKey("BackupLight"), Is.True);
            Assert.That(poweredLight.Components.ContainsKey("Battery"), Is.True);
            Assert.That(prototypes.TryIndex(BaseLightbulb, out var bulb), Is.True);
            Assert.That(bulb!.Components.ContainsKey("FlickeringBulb"), Is.True);
            Assert.That(prototypes.TryIndex(BaseApc, out var apc), Is.True);
            Assert.That(apc!.Components.ContainsKey("ApcLighting"), Is.True);
            Assert.That(prototypes.TryIndex(DeltaAlert, out var delta), Is.True);
            Assert.That(delta!.DimmedLightMultiplier, Is.EqualTo(0.2f).Within(0.001f));
            Assert.That(prototypes.TryIndex(EpsilonAlert, out var epsilon), Is.True);
            Assert.That(epsilon!.DimmedLightMultiplier, Is.EqualTo(0f).Within(0.001f));
            Assert.That(prototypes.HasIndex(NightShiftEvent), Is.True);
        });
    }

    [Test]
    public async Task ColorGradePrototypesAreLoaded()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new ProtoId<AlertColorGradesPrototype>("Default")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ColorGradePrototype>("GradeAlertRed")), Is.True);
        });
    }
}
