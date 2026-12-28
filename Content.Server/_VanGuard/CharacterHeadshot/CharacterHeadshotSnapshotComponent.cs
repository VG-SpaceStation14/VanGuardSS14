namespace Content.Server._VanGuard.CharacterHeadshot;

/// <summary>
/// Server-only image bytes for a spawned character. This is never sent as component state;
/// clients receive the image through an explicit card request.
/// </summary>
[RegisterComponent]
public sealed partial class CharacterHeadshotSnapshotComponent : Component
{
    public byte[] Image = [];
    public string Hash = string.Empty;
}
