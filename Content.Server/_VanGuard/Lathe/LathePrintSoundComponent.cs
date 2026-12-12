using Robust.Shared.Audio;

namespace Content.Server._VanGuard.Lathe;

/// <summary>
/// Played while a lathe is producing. The server keeps the looping stream here so it can be
/// stopped when production ends.
/// </summary>
[RegisterComponent]
public sealed partial class LathePrintSoundComponent : Component
{
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_VanGuard/Machines/lathe_print.ogg");

    [ViewVariables]
    public EntityUid? Stream;
}
