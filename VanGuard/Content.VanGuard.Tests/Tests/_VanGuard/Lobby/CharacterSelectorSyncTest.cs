#nullable enable
using System.Linq;
using Content.Client.Lobby;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Lobby;

[TestFixture]
public sealed class CharacterSelectorSyncTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    public async Task CreatingCharacterSelectsItForTheSelectorAndEditor()
    {
        await RunTicksSync(15);

        var preferences = Client.Resolve<IClientPreferencesManager>();
        var ui = Client.Resolve<IUserInterfaceManager>();

        await Client.WaitPost(() =>
        {
            var before = preferences.Preferences!.Characters.Keys.ToHashSet();
            ui.GetUIController<LobbyUIController>().CreateCharacterAndOpenSetup();

            var after = preferences.Preferences!.Characters.Keys.ToHashSet();
            var created = after.Except(before).Single();
            Assert.That(preferences.Preferences.SelectedCharacterIndex, Is.EqualTo(created),
                "the newly created character must be the one selected for spawning");
        });
    }
}
