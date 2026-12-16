using System.Linq;
using Content.Shared._VanGuard.Medicine.Blood;
using Content.Shared.Body.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VanGuard.Medicine.Blood;

/// <summary>
///     Assigns blood types to mobs based on the reagents of their bloodstream and answers
///     compatibility questions.
/// </summary>
public sealed partial class BloodTypeSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    ///     Returns the blood type of a mob, assigning one if it has never been assigned.
    /// </summary>
    public ProtoId<BloodTypePrototype>? EnsureType(EntityUid mob)
    {
        if (TryComp<BloodTypeComponent>(mob, out var known) && known.Type is { } knownType)
            return knownType;

        if (!TryComp<BloodstreamComponent>(mob, out var bloodstream))
            return null;

        var reagents = bloodstream.BloodReferenceSolution.Contents
            .Select(reagent => reagent.Reagent.Prototype)
            .ToHashSet();

        if (reagents.Count == 0)
            return null;

        var candidates = _proto.EnumeratePrototypes<BloodTypePrototype>()
            .Where(type => type.Reagents.Overlaps(reagents))
            .ToList();

        if (candidates.Count == 0)
            return null;

        var chosen = _random.Pick(candidates);
        var component = EnsureComp<BloodTypeComponent>(mob);
        component.Type = chosen.ID;
        Dirty(mob, component);
        return chosen.ID;
    }

    /// <summary>
    ///     Whether a donor blood type can be given to the recipient without a reaction.
    /// </summary>
    public bool CanTransfuse(EntityUid recipient, ProtoId<BloodTypePrototype> donor)
    {
        var recipientTypeId = EnsureType(recipient);
        if (recipientTypeId is not { } recipientType)
            return false;

        if (recipientType == donor)
            return true;

        if (!_proto.TryIndex(donor, out var donorProto) || !_proto.TryIndex(recipientType, out var recipientProto))
            return false;

        if (donorProto.UniversalDonor)
            return true;

        return recipientProto.Accepts.Contains(donor);
    }

    /// <summary>
    ///     Returns the localized name of a mob's blood type.
    /// </summary>
    public string GetBloodTypeName(EntityUid mob)
    {
        if (EnsureType(mob) is not { } typeId || !_proto.TryIndex(typeId, out var type))
            return string.Empty;

        return Loc.GetString(type.Name);
    }

    public float GetMismatchToxin(ProtoId<BloodTypePrototype> donor, float amount)
    {
        if (!_proto.TryIndex(donor, out var type))
            return amount * 0.35f;

        return amount * type.MismatchToxinPerUnit;
    }
}
