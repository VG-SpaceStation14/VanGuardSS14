#nullable enable
using System.Linq;
using Content.Client._VanGuard.Light;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.Light.ColorGrading;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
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
