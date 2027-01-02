#nullable enable
using Content.Client._VanGuard.Trail;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class TrailEffectTest : GameTest
{
    [Test]
    public async Task ObserversReceiveTheDefaultTrail()
    {
        var map = await Pair.CreateTestMap();
        NetEntity ghost = default;

        await Server.WaitPost(() => ghost = SEntMan.GetNetEntity(SSpawnAtPosition("MobObserver", map.GridCoords)));
        await Pair.RunUntilSynced();

        var found = false;
        for (var attempt = 0; attempt < 30 && !found; attempt++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                found = CEntMan.TryGetEntity(ghost, out var clientGhost)
                    && clientGhost is { } uid
                    && CEntMan.HasComponent<TrailComponent>(uid);
            });
        }

        Assert.That(found, Is.True, "The client did not add a TrailComponent to the observer.");
    }
}
