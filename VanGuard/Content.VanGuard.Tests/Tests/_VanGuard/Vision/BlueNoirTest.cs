#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Clothing.ModularHud.Components;
using Content.Shared._VanGuard.Vision;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Vision;

[TestFixture]
public sealed class BlueNoirTest : GameTest
{
    [Test]
    public async Task BlueNoirGogglesAndShaderExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new EntProtoId("ClothingEyesGlassesBlueNoir")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("CP14BlueNoir")), Is.True);
        });

        var map = await Pair.CreateTestMap();
        EntityUid goggles = default;
        await Server.WaitPost(() => goggles = SSpawnAtPosition("ClothingEyesGlassesBlueNoir", map.GridCoords));
        await Server.WaitAssertion(() =>
        {
            var hud = SEntMan.GetComponent<ModularHudComponent>(goggles);
            Assert.That(hud.ModuleContainer, Is.Not.Null);
            Assert.That(hud.ModuleContainer!.ContainedEntities.Any(module =>
                SEntMan.HasComponent<BlueNoirOverlayComponent>(module)), Is.True,
                "the blue-noir goggles must carry the blue-noir effect as a modular HUD module");
        });
    }
}
