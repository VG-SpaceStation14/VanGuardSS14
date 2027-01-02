#nullable enable
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class CyberspaceTest : GameTest
{
    [Test]
    public async Task CyberspaceShadersAreRegistered()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("CyberspaceFloor")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("CyberspaceWall")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("CyberspaceDoor")), Is.True);
        });
    }
}
