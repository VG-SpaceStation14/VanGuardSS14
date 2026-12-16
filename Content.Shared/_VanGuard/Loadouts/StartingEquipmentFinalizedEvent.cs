using Content.Shared.Preferences.Loadouts;

namespace Content.Shared._VanGuard.Loadouts;

/// <summary>
///     Raised after a spawned entity has received all of its starting equipment and job specials.
///     Used to normalize the round-start placement of the PDA and ID card.
/// </summary>
[ByRefEvent]
public record struct StartingEquipmentFinalizedEvent(EntityUid Entity, RoleLoadout? Loadout);
