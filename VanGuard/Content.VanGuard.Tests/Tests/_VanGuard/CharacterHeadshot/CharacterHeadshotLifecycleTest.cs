#nullable enable
using System.Numerics;
using Content.Server._VanGuard.CharacterHeadshot;
using Content.Server.Cloning;
using Content.Shared._VanGuard.CharacterHeadshot;
using Content.Shared.Trigger.Systems;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.CharacterHeadshot;

[TestFixture]
public sealed class CharacterHeadshotLifecycleTest : GameTest
{
    [Test]
    public async Task CloningCopiesHeadshotSnapshot()
    {
        var map = await Pair.CreateTestMap();
        EntityUid source = default;
        EntityUid clone = default;

        await Server.WaitPost(() =>
        {
            source = SSpawnAtPosition("MobHuman", map.GridCoords);
            clone = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));

            var snapshot = SEntMan.AddComponent<CharacterHeadshotSnapshotComponent>(source);
            snapshot.Image = [1, 2, 3, 4];
            snapshot.Hash = "test";
            SEntMan.AddComponent<CharacterHeadshotComponent>(source);

            SEntMan.System<CloningSystem>().CloneComponents(source, clone, "Body");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CharacterHeadshotComponent>(clone), Is.True);
            Assert.That(SEntMan.TryGetComponent<CharacterHeadshotSnapshotComponent>(clone, out var snapshot), Is.True);
            Assert.That(snapshot!.Image, Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
            Assert.That(snapshot.Hash, Is.EqualTo("test"));
        });
    }

    [Test]
    public async Task DnaScrambleRemovesHeadshot()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);

            var snapshot = SEntMan.AddComponent<CharacterHeadshotSnapshotComponent>(mob);
            snapshot.Image = [1, 2, 3, 4];
            SEntMan.AddComponent<CharacterHeadshotComponent>(mob);

            var ev = new DnaScrambledEvent(mob);
            SEntMan.EventBus.RaiseLocalEvent(mob, ref ev, broadcast: true);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CharacterHeadshotComponent>(mob), Is.False);
            Assert.That(SEntMan.HasComponent<CharacterHeadshotSnapshotComponent>(mob), Is.False);
        });
    }
}
