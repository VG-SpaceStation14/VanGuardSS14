// VG-Tweak Start: voice profiles
using Content.Client._VanGuard.VoiceProfiles;
// VG-Tweak End
using Content.Shared.Corvax.CCCVars;
// VG-Tweak Start: character sex is used to keep the general randomizer consistent.
using Content.Shared.Humanoid;
// VG-Tweak End
using Robust.Client.UserInterface;
// VG-Tweak Start: resolve the voice client system from the editor randomizer.
using Robust.Shared.IoC;
// VG-Tweak End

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

        // VG-Tweak Start: seed the tab with the current character before the
        // first server state arrives, so sex eligibility is correct immediately.
        _ttsTab.UpdateProfile(Profile);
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

    // VG-Tweak Start: the "Voice" randomizer parameter re-rolls the server-owned
    // personal voice after the local character preview has been randomized.
    private void RandomizeVoiceFromGeneralRandomizer()
    {
        if (!_cfgManager.GetCVar(CCCVars.TTSEnabled) || Profile == null)
            return;

        var voice = IoCManager.Resolve<IEntitySystemManager>()
            .GetEntitySystem<VoiceProfileClientSystem>();
        var currentVoice = voice.State?.Personal;
        if (currentVoice == null)
            return;

        // A fixed-sex character can only use a matching voice.  If the local
        // character sex changed in this preview, defer the voice roll to Save;
        // SetProfile will regenerate it for the newly saved sex.  Otherwise the
        // existing server randomize can run immediately with the correct sex.
        if (Profile.Sex is Sex.Male or Sex.Female)
        {
            var wanted = Profile.Sex == Sex.Male ? "Male" : "Female";
            if (!string.Equals(currentVoice.Recipe.Sex, wanted, StringComparison.Ordinal))
                return;

            voice.Randomize(wanted);
            return;
        }

        voice.Randomize();
    }
    // VG-Tweak End

}
