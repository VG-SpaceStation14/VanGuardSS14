#nullable enable
using Content.Client._VanGuard.Trail;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class ProjectileTrailTest : GameTest
{
    [Test]
    public async Task ProjectilesReceiveATrailOnTheClient()
    {
        var map = await Pair.CreateTestMap();
        NetEntity projectile = default;

        await Server.WaitPost(() =>
        {
            projectile = SEntMan.GetNetEntity(SSpawnAtPosition("BulletPistol", map.GridCoords));
        });
        await Pair.RunUntilSynced();

        var found = false;
        for (var attempt = 0; attempt < 30 && !found; attempt++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                found = CEntMan.TryGetEntity(projectile, out var clientProjectile)
                    && clientProjectile is { } uid
                    && CEntMan.HasComponent<TrailComponent>(uid);
            });
        }

        Assert.That(found, Is.True, "The client did not add a TrailComponent to the projectile.");
    }
}
