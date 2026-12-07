#nullable enable
using System.Numerics;
using Content.Client._VanGuard.Character.SeeOver;
using Content.Shared._VanGuard.Character.SeeOver;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.Character;

[TestFixture]
[NonParallelizable]
public sealed class SeeOverTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task DionaAndNymphSeeOverKudzu()
    {
        var map = await Pair.CreateTestMap();
        EntityUid kudzu = default;
        EntityUid diona = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            kudzu = SSpawnAtPosition("Kudzu", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));
            diona = SSpawnAtPosition("MobDiona", new EntityCoordinates(map.Grid, new Vector2(0f, 0f)));
            human = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, new Vector2(-1f, 0f)));
        });

        await RunTicksSync(5);

        var clientKudzu = ToClientUid(kudzu);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<SeeOverVisualsComponent>(clientKudzu), Is.True,
                "kudzu must carry the client-side see-over component");
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientKudzu).DrawDepth, Is.EqualTo(10),
                "kudzu must start at its normal draw depth");
        });

        Assert.That(await Attach(diona), Is.True);
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientKudzu).DrawDepth, Is.EqualTo(-5),
                "a diona must see kudzu below its own sprite");
        });

        Assert.That(await Attach(human), Is.True);
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientKudzu).DrawDepth, Is.EqualTo(10),
                "the override must be removed for viewers without the group");
        });
    }

    [Test]
    public async Task DionaNymphHasKudzuGroup()
    {
        var map = await Pair.CreateTestMap();
        EntityUid nymph = default;

        await Server.WaitPost(() =>
        {
            nymph = SSpawnAtPosition("MobDionaNymph", new EntityCoordinates(map.Grid, Vector2.Zero));
        });

        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<SeeOverComponent>(nymph, out var seeOver), Is.True);
            Assert.That(seeOver!.Groups, Does.Contain("kudzu"));
        });
    }

    private async Task<bool> Attach(EntityUid mob)
    {
        var attached = false;
        await Server.WaitPost(() =>
            attached = Server.PlayerMan.SetAttachedEntity(ServerSession!, mob, force: true));

        return attached;
    }
}
