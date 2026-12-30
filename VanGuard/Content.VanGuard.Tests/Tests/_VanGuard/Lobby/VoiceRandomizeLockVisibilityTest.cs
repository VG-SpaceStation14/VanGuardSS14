#nullable enable
using Content.Client.Humanoid;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.Client.UserInterface.ControlExtensions;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._VanGuard.Lobby;

/// <summary>
/// Verifies that the Voice randomize lock entry of the humanoid profile editor
/// is hidden whenever the server-side TTS feature is disabled, and shown again
/// when TTS is re-enabled at runtime.
/// </summary>
[TestFixture]
public sealed class VoiceRandomizeLockVisibilityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    public async Task VoiceRandomizeLock_HiddenWhenTtsDisabled()
    {
        // The default value of CCCVars.TTSEnabled is false, so no explicit SetCVar is needed
        // for this assertion. We still assert it for clarity.
        HumanoidProfileEditor? editor = null;

        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.Resolve<IConfigurationManager>().GetCVar<bool>(CCCVars.TTSEnabled), Is.False);

            editor = new HumanoidProfileEditor(
                Client.Resolve<IClientPreferencesManager>(),
                Client.Resolve<IConfigurationManager>(),
                CEntMan,
                Client.Resolve<IFileDialogManager>(),
                Client.Resolve<ILogManager>(),
                Client.Resolve<IPlayerManager>(),
                CProtoMan,
                Client.Resolve<IResourceManager>(),
                Client.Resolve<JobRequirementsManager>(),
                Client.Resolve<MarkingManager>());

            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male), 0);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var button = FindVoiceButton(editor!);
            Assert.That(button, Is.Not.Null, "Voice randomize lock button must exist in the editor tree");
            Assert.That(button!.Visible, Is.False,
                "Voice randomize lock button must be hidden while TTS is disabled");
        });

        await Client.WaitAssertion(() => editor!.Dispose());
    }

    [Test]
    public async Task VoiceRandomizeLock_ShownWhenTtsEnabled()
    {
        HumanoidProfileEditor? editor = null;

        await Client.WaitAssertion(() =>
        {
            Client.Resolve<IConfigurationManager>().SetCVar(CCCVars.TTSEnabled, true);

            editor = new HumanoidProfileEditor(
                Client.Resolve<IClientPreferencesManager>(),
                Client.Resolve<IConfigurationManager>(),
                CEntMan,
                Client.Resolve<IFileDialogManager>(),
                Client.Resolve<ILogManager>(),
                Client.Resolve<IPlayerManager>(),
                CProtoMan,
                Client.Resolve<IResourceManager>(),
                Client.Resolve<JobRequirementsManager>(),
                Client.Resolve<MarkingManager>());

            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male), 0);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var button = FindVoiceButton(editor!);
            Assert.That(button, Is.Not.Null, "Voice randomize lock button must exist in the editor tree");
            Assert.That(button!.Visible, Is.True,
                "Voice randomize lock button must be visible while TTS is enabled");
        });

        await Client.WaitAssertion(() => editor!.Dispose());
    }

    private static RandomizeLockButton? FindVoiceButton(HumanoidProfileEditor editor)
    {
        foreach (var control in editor.GetControlOfType<RandomizeLockButton>(fullTreeSearch: true))
        {
            if (control.For == HumanoidCharacterProfile.RandomizeCfg.Voice)
                return control;
        }

        return null;
    }
}
