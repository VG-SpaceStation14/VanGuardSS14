#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.DisplacementMap;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class ImpactVisualTest : GameTest
{
    [Test]
    public async Task ImpactVisualPrototypesExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new EntProtoId("ImpactEffect")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("BulletHoleEffect")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("ImpactSparksEffect")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<DisplacementDataPrototype>("ImpactDisplacement")), Is.True);
        });
    }
}
