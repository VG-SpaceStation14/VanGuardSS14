#nullable enable
using Content.Server.Lathe.Components;
using Content.Server._VanGuard.Lathe;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Lathe;

[TestFixture]
[NonParallelizable]
public sealed class LathePrintSoundTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task TechFabAlsoStartsThePrintLoop()
    {
        var map = await Pair.CreateTestMap();
        EntityUid lathe = default;

        await Server.WaitPost(() => lathe = SSpawnAtPosition("SecurityTechFab", map.GridCoords));
        await RunTicksSync(3);

        await Server.WaitPost(() => SEntMan.EnsureComponent<LatheProducingComponent>(lathe));
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var sound = SEntMan.GetComponent<LathePrintSoundComponent>(lathe);
            Assert.That(sound.Stream, Is.Not.Null, "techfabs must use the same print loop");
        });
    }

    [Test]
    public async Task ProducingLatheStartsAndStopsTheLoop()
    {
        var map = await Pair.CreateTestMap();
        EntityUid lathe = default;

        await Server.WaitPost(() => lathe = SSpawnAtPosition("Autolathe", map.GridCoords));
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<LathePrintSoundComponent>(lathe), Is.False);
        });

        await Server.WaitPost(() => SEntMan.EnsureComponent<LatheProducingComponent>(lathe));
        await RunTicksSync(3);

        EntityUid? stream = null;
        await Server.WaitAssertion(() =>
        {
            var sound = SEntMan.GetComponent<LathePrintSoundComponent>(lathe);
            Assert.That(sound.Stream, Is.Not.Null, "a producing lathe must start its print loop");
            stream = sound.Stream;
            Assert.That(SEntMan.EntityExists(stream!.Value), Is.True);
        });

        await Server.WaitPost(() => SEntMan.RemoveComponent<LatheProducingComponent>(lathe));
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var sound = SEntMan.GetComponent<LathePrintSoundComponent>(lathe);
            Assert.That(sound.Stream, Is.Null, "the print loop must stop when production ends");
            Assert.That(SEntMan.EntityExists(stream!.Value), Is.False);
        });
    }
}
