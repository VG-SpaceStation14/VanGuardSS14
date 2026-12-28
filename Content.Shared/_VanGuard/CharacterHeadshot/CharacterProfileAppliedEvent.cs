using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.Shared._VanGuard.CharacterHeadshot;

/// <summary>
/// Raised after a humanoid character has been spawned from a character profile.
/// VanGuard systems can use this to attach presentation data without changing
/// the standard spawning flow.
/// </summary>
[ByRefEvent]
public record struct CharacterProfileAppliedEvent(EntityUid Entity, HumanoidCharacterProfile Profile);
