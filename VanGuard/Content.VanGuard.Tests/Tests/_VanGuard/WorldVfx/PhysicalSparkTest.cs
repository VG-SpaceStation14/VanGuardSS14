#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.Components;
using Content.Shared._VanGuard.Sparks.Components;
using Content.Shared.IgnitionSource;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class PhysicalSparkTest : GameTest
{
    [Test]
    public async Task StructureSparksArePhysicalAndIgnite()
    {
        var map = await Pair.CreateTestMap();
        EntityUid airlock = default;
        EntityUid spark = default;

        await Server.WaitPost(() =>
        {
            airlock = SSpawnAtPosition("Airlock", map.GridCoords);
            spark = SSpawnAtPosition("ESEffectSparks", map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ESSparkOnHitComponent>(airlock), Is.True);
            Assert.That(SEntMan.HasComponent<IgnitionSourceComponent>(spark), Is.True);
            Assert.That(SEntMan.HasComponent<IgniteOnCollideComponent>(spark), Is.True);
        });
    }
}
