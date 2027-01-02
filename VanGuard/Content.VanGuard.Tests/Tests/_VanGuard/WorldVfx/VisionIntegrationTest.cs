#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Research.Prototypes;
using Content.Shared.Lathe;
using NUnit.Framework;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class VisionIntegrationTest : GameTest
{
    [Test]
    public async Task VisionGearIsResearchableCraftableAndLocalized()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var loc = Client.ResolveDependency<ILocalizationManager>();

            Assert.That(prototypes.HasIndex(new ProtoId<TechnologyPrototype>("AdvancedOptics")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<TechnologyPrototype>("NullSpaceOptics")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<LatheRecipePrototype>("ClothingEyesNightVision")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<LatheRecipePrototype>("ClothingEyesGlassesBlueNoir")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<LatheRecipePrototype>("ClothingEyesGlassesNullSpace")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<LatheRecipePrototype>("ClothingEyesTacticalVisor")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<LatheRecipePrototype>("TacticalVisorAdministrationCircuitboard")), Is.True);
            Assert.That(loc.HasString("ent-ClothingEyesNightVision"), Is.True);
            Assert.That(loc.HasString("ent-ClothingEyesGlassesBlueNoir"), Is.True);
            Assert.That(loc.HasString("ent-ClothingEyesGlassesNullSpace"), Is.True);
            Assert.That(loc.HasString("ent-ClothingEyesTacticalVisor"), Is.True);
        });
    }
}
