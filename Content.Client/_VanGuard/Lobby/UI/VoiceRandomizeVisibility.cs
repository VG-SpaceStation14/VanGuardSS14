using Content.Client.Lobby.UI;
using Content.Client.UserInterface.ControlExtensions;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._VanGuard.Lobby.UI;

/// <summary>
/// Toggles the visibility of the Voice randomize lock entry in the humanoid
/// profile editor based on whether the server-side TTS feature is enabled.
/// </summary>
public static class VoiceRandomizeVisibility
{
    /// <summary>
    /// Hides the Voice randomize lock button when TTS is disabled, and
    /// subscribes to future changes of <see cref="CCCVars.TTSEnabled"/> so the
    /// button reacts when the value flips at runtime.
    /// </summary>
    public static void Apply(HumanoidProfileEditor editor, IConfigurationManager cfg)
    {
        var voiceButton = FindVoiceButton(editor);
        if (voiceButton == null)
            return;

        void Update(bool enabled) => voiceButton.Visible = enabled;

        Update(cfg.GetCVar<bool>(CCCVars.TTSEnabled));
        cfg.OnValueChanged(CCCVars.TTSEnabled, Update, invokeImmediately: false);
    }

    private static RandomizeLockButton? FindVoiceButton(HumanoidProfileEditor editor)
    {
        foreach (var button in editor.GetControlOfType<RandomizeLockButton>(fullTreeSearch: true))
        {
            if (button.For == HumanoidCharacterProfile.RandomizeCfg.Voice)
                return button;
        }

        return null;
    }
}
