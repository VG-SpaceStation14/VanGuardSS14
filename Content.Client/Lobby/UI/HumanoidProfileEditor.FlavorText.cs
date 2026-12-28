// VG-Tweak Start: character headshots
using Content.Client._VanGuard.CharacterHeadshot;
// VG-Tweak End
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private bool _allowFlavorText;

    // VG-Tweak Start: character headshots live alongside the description.
    private CharacterDescriptionTab? _flavorText;
    // VG-Tweak End
    private TextEdit? _flavorTextEdit;

    /// <summary>
    /// Refreshes the flavor text editor status.
    /// </summary>
    public void RefreshFlavorText()
    {
        if (_allowFlavorText)
        {
            if (_flavorText != null)
                return;

            // VG-Tweak Start: character headshots live alongside the description.
            _flavorText = new CharacterDescriptionTab();
            // VG-Tweak End
            TabContainer.AddChild(_flavorText);
            TabContainer.SetTabTitle(TabContainer.ChildCount - 1, Loc.GetString("humanoid-profile-editor-flavortext-tab"));
            // VG-Tweak Start: character headshots live alongside the description.
            _flavorTextEdit = _flavorText.TextControl.CFlavorTextInput;
            // VG-Tweak End

            _flavorText.OnFlavorTextChanged += OnFlavorTextChange;
            // VG-Tweak Start: character headshots live alongside the description.
            _flavorText.OnHeadshotUrlChanged += OnHeadshotUrlChange;
            SyncHeadshotUrlEdit();
            // VG-Tweak End
        }
        else
        {
            if (_flavorText == null)
                return;

            TabContainer.RemoveChild(_flavorText);
            _flavorText.OnFlavorTextChanged -= OnFlavorTextChange;
            // VG-Tweak Start: character headshots live alongside the description.
            _flavorText.OnHeadshotUrlChanged -= OnHeadshotUrlChange;
            // VG-Tweak End
            _flavorText.Dispose();
            _flavorTextEdit?.Dispose();
            _flavorTextEdit = null;
            _flavorText = null;
        }
    }

    private void OnFlavorTextChange(string content)
    {
        if (Profile is null)
            return;

        Profile = Profile.WithFlavorText(content);
        SetDirty();
    }

    private void UpdateFlavorTextEdit()
    {
        if (_flavorTextEdit != null)
        {
            _flavorTextEdit.TextRope = new Rope.Leaf(Profile?.FlavorText ?? "");
        }

        // VG-Tweak Start: character headshots live alongside the description.
        SyncHeadshotUrlEdit();
        // VG-Tweak End
    }
}
