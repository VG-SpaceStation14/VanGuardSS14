using Robust.Shared.GameObjects;

namespace Content.Shared._VanGuard.CharacterHeadshot;

/// <summary>
/// Raised locally after the standard Details tooltip has been populated.
/// The client headshot system uses it to request and attach the character image.
/// </summary>
[ByRefEvent]
public record struct CharacterHeadshotDetailsOpenedEvent(EntityUid User, EntityUid Target);
