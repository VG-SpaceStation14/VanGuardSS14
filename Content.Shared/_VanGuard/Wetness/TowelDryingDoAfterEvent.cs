using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Wetness;

/// <summary>
/// Completed after a towel has been rubbed over a wet person for long enough to dry some of the
/// water off.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class TowelDryingDoAfterEvent : SimpleDoAfterEvent;
