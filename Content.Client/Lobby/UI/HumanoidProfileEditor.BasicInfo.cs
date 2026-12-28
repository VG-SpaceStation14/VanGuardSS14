
using Content.Shared.Preferences;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private void SetName(string newName)
    {
        Profile = Profile?.WithName(newName);
        SetDirty();

        if (!IsDirty)
            return;

        SpriteView.SetName(newName);
    }

    private void UpdateNameEdit()
    {
        NameEdit.Text = Profile?.Name ?? "";
    }

    /// <summary>
    /// Randomize values selectively while respecting locked values.
    /// </summary>
    private void RandomizeProfile()
    {
        // VG-Tweak Start: the voice is a server-owned parameter; remember whether
        // this randomization included it before rebuilding the local preview.
        var randomizeCfg = RandomizeLockButton.RandomizeCfg;
        Profile = Profile == null
            ? HumanoidCharacterProfile.Random()
            : HumanoidCharacterProfile.Random(randomizeCfg, Profile!);
        SetProfile(Profile, CharacterSlot);
        SetDirty();

        if ((randomizeCfg & HumanoidCharacterProfile.RandomizeCfg.Voice) != 0)
            RandomizeVoiceFromGeneralRandomizer();
        // VG-Tweak End
    }
}
