#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Combat;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class ProjectileTracerTest : GameTest
{
    [Test]
    public async Task ProjectilesReceiveATracerSpriteOnTheClient()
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
                if (!CEntMan.TryGetEntity(projectile, out var clientProjectile)
                    || clientProjectile is not { } uid
                    || !CEntMan.HasComponent<ProjectileTracerComponent>(uid))
                    return;

                var query = CEntMan.EntityQueryEnumerator<MetaDataComponent>();
                while (query.MoveNext(out _, out var meta))
                {
                    if (meta.EntityPrototype?.ID == "HitscanEffect")
                    {
                        found = true;
                        break;
                    }
                }
            });
        }

        Assert.That(found, Is.True, "The client did not add the tracer sprite layer to the projectile.");
    }
}
