using Content.Shared.Damage;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     Raised on a body when one of its parts is severed.
/// </summary>
[ByRefEvent]
public readonly record struct PartSeveredEvent(EntityUid Body, EntityUid Organ, ProtoId<AnatomyPartPrototype> Part);

/// <summary>
///     Raised on a body when a severed part is reattached.
/// </summary>
[ByRefEvent]
public readonly record struct PartAttachedEvent(EntityUid Body, EntityUid Organ, ProtoId<AnatomyPartPrototype> Part);

/// <summary>
///     Raised on a body when localized damage of one of its parts changes.
/// </summary>
[ByRefEvent]
public readonly record struct PartDamageChangedEvent(
    EntityUid Body,
    EntityUid Organ,
    ProtoId<AnatomyPartPrototype> Part,
    DamageSpecifier Delta);
