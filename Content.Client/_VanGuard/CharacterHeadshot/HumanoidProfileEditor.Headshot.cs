namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private void OnHeadshotUrlChange(string content)
    {
        if (Profile is null)
            return;

        Profile = Profile.WithHeadshotUrl(content);
        SetDirty();
    }

    private void SyncHeadshotUrlEdit()
    {
        _flavorText?.SetHeadshotUrl(Profile?.HeadshotUrl ?? string.Empty);
    }
}
