#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.NullSpace.Components;
using Content.Shared.Eye;
using Content.Shared.Overlays;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class NullSpaceVisionTest : GameTest
{
    [Test]
    public async Task NullSpaceGogglesAndShaderExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("NullSpaceShader")), Is.True);
            Assert.That((int) VisibilityFlags.NullSpace, Is.EqualTo(1 << 5));
        });

        var map = await Pair.CreateTestMap();
        EntityUid goggles = default;
        await Server.WaitPost(() => goggles = SSpawnAtPosition("ClothingEyesGlassesNullSpace", map.GridCoords));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ShowNullSpaceComponent>(goggles), Is.True);
            Assert.That(SEntMan.HasComponent<NightVisionComponent>(goggles), Is.True);
        });
    }
}
