#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Eye;
using Content.Shared.Overlays;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Vision;

[TestFixture]
public sealed class VisionMiscTest : GameTest
{
    [Test]
    public async Task RemainingVisionShadersAreRegistered()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("XenoShader")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("CycloriteShader")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("CircleMask")), Is.True);
        });
    }

    [Test]
    public async Task DarkenedVisionIsOnSpeciesAndWeldingGear()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid mask = default;

        await Server.WaitPost(() =>
        {
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            mask = SSpawnAtPosition("ClothingHeadHatWelding", map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<DarkenedVisionComponent>(human), Is.True);
            Assert.That(SEntMan.HasComponent<VisionDarkenerComponent>(mask), Is.True);
        });
    }
}
