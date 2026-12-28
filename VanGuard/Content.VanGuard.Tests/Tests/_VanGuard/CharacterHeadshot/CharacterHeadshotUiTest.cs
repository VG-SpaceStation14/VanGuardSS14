#nullable enable
using Content.Client._VanGuard.CharacterHeadshot;
using Content.IntegrationTests.Fixtures;

namespace Content.IntegrationTests.Tests._VanGuard.CharacterHeadshot;

[TestFixture]
public sealed class CharacterHeadshotUiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true };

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
}
