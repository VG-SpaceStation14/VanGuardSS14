// VG-Tweak Start: voice profiles
using Content.Client._VanGuard.VoiceProfiles;
// VG-Tweak End
using Content.Shared.Corvax.CCCVars;
using Robust.Client.UserInterface;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    // VG-Tweak Start: server-backed VanGuard voice profile tab
    private VoiceProfileTab? _ttsTab;
    // VG-Tweak End

    private void RefreshVoiceTab()
    {
        if (!_cfgManager.GetCVar(CCCVars.TTSEnabled))
            return;

        // VG-Tweak Start: replace the legacy prototype list
        _ttsTab = new VoiceProfileTab();
        // VG-Tweak End
        var children = new List<Control>();
        foreach (var child in TabContainer.Children)
            children.Add(child);

        TabContainer.RemoveAllChildren();

        for (int i = 0; i < children.Count; i++)
        {
            if (i == 1) // Set the tab to the 2nd place.
            {
                TabContainer.AddChild(_ttsTab);
            }
            TabContainer.AddChild(children[i]);
        }

        TabContainer.SetTabTitle(1, Loc.GetString("humanoid-profile-editor-voice-tab"));

        // VG-Tweak Start: the new editor owns profile selection and preview
        // through the dedicated client system; the legacy prototype list is no
        // longer part of this tab.
        _ttsTab.OnProfileSelected += voiceId =>
        {
            SetTtsProfile(voiceId);
            _ttsTab.UpdateProfile(Profile);
        };
        // VG-Tweak End
    }

    private void UpdateTTSVoicesControls()
    {
        if (_ttsTab is null)
            return;

        // VG-Tweak Start
        _ttsTab.UpdateProfile(Profile);
        // VG-Tweak End
    }

    // VG-Tweak Start: selected immutable voice profile for this character.
    private void SetTtsProfile(string? voiceId)
    {
        Profile = Profile?.WithTtsProfile(voiceId);
        IsDirty = true;
    }
    // VG-Tweak End
}
