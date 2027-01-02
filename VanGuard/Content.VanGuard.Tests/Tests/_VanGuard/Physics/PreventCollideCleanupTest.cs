#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Physics;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Physics;

[TestFixture]
public sealed class PreventCollideCleanupTest : GameTest
{
    [Test]
    public async Task DeletingIgnoredEntityClearsNetworkedReference()
    {
        var map = await Pair.CreateTestMap();
        EntityUid holder = default;
        EntityUid ignored = default;

        await Server.WaitPost(() =>
        {
            holder = SSpawnAtPosition("MobHuman", map.GridCoords);
            ignored = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.EnsureComponent<PreventCollideComponent>(holder).Uid = ignored;
        });

        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<PreventCollideComponent>(holder).Uid, Is.EqualTo(ignored)));

        await Server.WaitPost(() => SEntMan.QueueDeleteEntity(ignored));
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<PreventCollideComponent>(holder).Uid, Is.EqualTo(EntityUid.Invalid),
                "a deleted PreventCollide target must be cleared so its networked EntityUid cannot dangle"));
    }
}
