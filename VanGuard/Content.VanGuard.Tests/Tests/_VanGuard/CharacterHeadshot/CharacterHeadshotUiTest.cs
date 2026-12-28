#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._VanGuard.CharacterHeadshot;
using Content.Server._VanGuard.CharacterHeadshot;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.CharacterHeadshot;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._VanGuard.CharacterHeadshot;

[TestFixture]
public sealed class CharacterHeadshotUiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    public async Task MarkerReplicatesToClient()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            target = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.AddComponent<CharacterHeadshotComponent>(target);
        });

        await RunTicksSync(5);
        var clientTarget = ToClientUid(target);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<CharacterHeadshotComponent>(clientTarget), Is.True);
        });
    }

    [Test]
    public async Task CardRequestOpensWindow()
    {
        var map = await Pair.CreateTestMap();
        EntityUid examiner = default;
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            examiner = SSpawnAtPosition("MobHuman", map.GridCoords);
            target = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));

            var snapshot = SEntMan.AddComponent<CharacterHeadshotSnapshotComponent>(target);
            snapshot.Image = CreateImage();
            snapshot.Hash = "test";
            SEntMan.AddComponent<CharacterHeadshotComponent>(target);

            Server.PlayerMan.SetAttachedEntity(ServerSession!, examiner, force: true);
        });

        await RunTicksSync(5);

        var clientExaminer = ToClientUid(examiner);
        var clientTarget = ToClientUid(target);
        var headshots = Client.System<CharacterHeadshotClientSystem>();

        await Client.WaitAssertion(() =>
        {
            var verbs = new GetVerbsEvent<ExamineVerb>(
                clientExaminer,
                clientTarget,
                null,
                null,
                true,
                true,
                true,
                new List<VerbCategory>());
            CEntMan.EventBus.RaiseLocalEvent(clientTarget, verbs);
            var expected = Loc.GetString("character-headshot-examine-verb");
            Assert.That(verbs.Verbs.Any(verb => verb.Text == expected), Is.True);
        });

        await Client.WaitPost(() => headshots.RequestCard(clientTarget));

        var field = typeof(CharacterHeadshotClientSystem).GetField(
            "_window",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(field, Is.Not.Null);

        CharacterHeadshotWindow? window = null;
        for (var i = 0; i < 20 && window == null; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() => window = (CharacterHeadshotWindow?) field!.GetValue(headshots));
        }

        Assert.That(window, Is.Not.Null);
        Assert.That(window!.HeadshotImage.Texture, Is.Not.Null);
        window.Close();
    }

    [Test]
    public async Task DescriptionTabBuilds()
    {
        await Client.WaitAssertion(() =>
        {
            var tab = new CharacterDescriptionTab();

            Assert.Multiple(() =>
            {
                Assert.That(tab.TextControl, Is.Not.Null);
                Assert.That(tab.HeadshotEditor, Is.Not.Null);
                Assert.That(tab.HeadshotEditor.UrlEdit, Is.Not.Null);
                Assert.That(tab.HeadshotEditor.PreviewButton, Is.Not.Null);
            });

            tab.Dispose();
        });
    }

    private static byte[] CreateImage()
    {
        using var image = new Image<Rgba32>(4, 4, new Rgba32(180, 90, 40, 255));
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }
}
