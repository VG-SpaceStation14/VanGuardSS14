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
        // TTSEnabled defaults to false on the server. Be defensive in case a
        // previous test flipped it on; restore the default before checking.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCCVars.TTSEnabled, false));
        await WaitForClientCVar(false);

        HumanoidProfileEditor? editor = null;
        try
        {
            await Client.WaitAssertion(() =>
            {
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
        }
        finally
        {
            if (editor is not null)
                await Client.WaitAssertion(() => editor.Dispose());
        }
    }

    [Test]
    public async Task VoiceRandomizeLock_ShownWhenTtsEnabled()
    {
        // TTSEnabled is a SERVER-owned CVar; flip it on the server and let the
        // replication channel propagate the value to the client.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCCVars.TTSEnabled, true));
        await WaitForClientCVar(true);

        HumanoidProfileEditor? editor = null;
        try
        {
            await Client.WaitAssertion(() =>
            {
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
        }
        finally
        {
            if (editor is not null)
                await Client.WaitAssertion(() => editor.Dispose());

            // Restore the default so other tests in the pool are not affected.
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CCCVars.TTSEnabled, false));
        }
    }

    private async Task WaitForClientCVar(bool expected)
    {
        // Replicated CVars are propagated to the client via network ticks; poll
        // the client's view until it agrees with the server.
        var clientCfg = Client.Resolve<IConfigurationManager>();
        for (var i = 0; i < 30; i++)
        {
            await RunTicksSync(1);
            if (clientCfg.GetCVar<bool>(CCCVars.TTSEnabled) == expected)
                return;
        }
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
