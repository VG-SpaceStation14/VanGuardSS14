#nullable enable
using Content.Server._VanGuard.TacticalVisor;
using Content.Shared._VanGuard.TacticalVisor;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Vision;

[TestFixture]
public sealed class TacticalVisorTest : GameTest
{
    [Test]
    public async Task TacticalVisorPrototypesAndShadersExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new EntProtoId("ClothingEyesTacticalVisor")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("ClothingEyesTacticalVisorV2")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("ComputerTacticalVisorAdministration")), Is.True);
            Assert.That(prototypes.HasIndex(new EntProtoId("TacticalVisorAdministrationCircuitboard")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("TacticalVisorPhosphor")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("TacticalVisorSquadOutline")), Is.True);
        });
    }

    [Test]
    public async Task TacticalVisorItemAndConsoleSpawnWithTheirComponents()
    {
        var map = await Pair.CreateTestMap();
        EntityUid visor = default;
        EntityUid console = default;

        await Server.WaitPost(() =>
        {
            visor = SSpawnAtPosition("ClothingEyesTacticalVisor", map.GridCoords);
            console = SSpawnAtPosition("ComputerTacticalVisorAdministration", map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<TacticalVisorComponent>(visor), Is.True);
            Assert.That(SEntMan.HasComponent<TacticalVisorConsoleComponent>(console), Is.True);
        });
    }
}
