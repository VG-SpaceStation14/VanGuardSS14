#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._VanGuard.CharacterHeadshot;
using Content.Client.Examine;
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.CharacterHeadshot;
using Content.Shared._VanGuard.CharacterHeadshot;
using Content.Shared.DetailExaminable;
using Content.Shared.Examine;
using Content.Shared.Verbs;
using Robust.Client.UserInterface.Controls;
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
    public async Task DetailsTooltipShowsHeadshot()
    {
        var map = await Pair.CreateTestMap();
        EntityUid examiner = default;
        EntityUid target = default;
        var image = CreateImage();

        await Server.WaitPost(() =>
        {
            examiner = SSpawnAtPosition("MobHuman", map.GridCoords);
            target = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, new Vector2(1f, 0f)));

            var details = SEntMan.AddComponent<DetailExaminableComponent>(target);
            details.Content = "1111";

            var snapshot = SEntMan.AddComponent<CharacterHeadshotSnapshotComponent>(target);
            snapshot.Image = image;
            snapshot.Hash = "test";
            SEntMan.AddComponent<CharacterHeadshotComponent>(target);

            Server.PlayerMan.SetAttachedEntity(ServerSession!, examiner, force: true);
        });

        await RunTicksSync(5);

        var clientExaminer = ToClientUid(examiner);
        var clientTarget = ToClientUid(target);

        await Client.WaitAssertion(() =>
        {
            CEntMan.EnsureComponent<ExaminerComponent>(clientExaminer).SkipChecks = true;
        });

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

            var detailsVerb = verbs.Verbs.First(verb =>
                verb.Text == Loc.GetString("detail-examinable-verb-text"));
            detailsVerb.Act!.Invoke();
        });

        var examine = Client.System<ExamineSystem>();
        var tooltipField = typeof(ExamineSystem).GetField(
            "_examineTooltipOpen",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(tooltipField, Is.Not.Null);

        TextureRect? headshot = null;
        for (var i = 0; i < 20 && headshot == null; i++)
        {
            await RunTicksSync(1);
            await Client.WaitAssertion(() =>
            {
                var popup = (Popup?) tooltipField!.GetValue(examine);
                var vBox = popup?.GetChild(0).GetChild(0);
                headshot = vBox?.Children.FirstOrDefault(child =>
                    child.Name == "VanguardCharacterHeadshot") as TextureRect;
            });
        }

        Assert.That(headshot, Is.Not.Null);
        Assert.That(headshot!.Texture, Is.Not.Null);

        var buttons = headshot.Parent?.Children.FirstOrDefault(child =>
            child.Name == "ExamineButtonsHBox");
        Assert.That(buttons, Is.Not.Null);
        Assert.That(headshot.GetPositionInParent(), Is.LessThan(buttons!.GetPositionInParent()));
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
