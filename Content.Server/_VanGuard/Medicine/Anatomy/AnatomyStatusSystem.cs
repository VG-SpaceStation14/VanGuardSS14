using System.Collections.Generic;
using System.Linq;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Builds the diagnostic view of an anatomy once, from the organ model itself. Every interface
///     (health analyze verb, health analyzer, health doll report) consumes this same data.
/// </summary>
public sealed partial class AnatomyStatusSystem : EntitySystem
{
    [Dependency] private AnatomySystem _anatomy = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>
    ///     Returns one entry for every part the body's species supports, including missing parts.
    /// </summary>
    public bool TryGetStatuses(EntityUid body, out List<AnatomyPartStatus> statuses)
    {
        statuses = new List<AnatomyPartStatus>();
        if (!_anatomy.EnsureAnatomy(body, out _))
            return false;

        foreach (var proto in _prototypes.EnumeratePrototypes<AnatomyPartPrototype>())
        {
            if (!_anatomy.IsPartSupported(body, proto.ID))
                continue;

            var present = _anatomy.TryGetPart(body, proto.ID, out var organ);
            MedicalPartComponent? part = null;
            if (present)
                TryComp(organ, out part);

            statuses.Add(new AnatomyPartStatus
            {
                Part = proto.ID,
                Present = present,
                Integrity = part?.Integrity ?? 0f,
                MaxIntegrity = part?.MaxIntegrity ?? proto.MaxIntegrity,
                Bleeding = part != null && part.BleedRate > 0f && !part.BleedSuppressed,
                Fractured = part?.Fractured ?? false,
                DollState = _anatomy.GetDollState(body, proto.ID),
                DollLayer = proto.DollLayer,
                ExtraDollStates = proto.ExtraDollStates.ToList(),
                Order = proto.DisplayOrder,
            });
        }

        statuses.Sort((a, b) =>
        {
            var order = a.Order.CompareTo(b.Order);
            return order != 0 ? order : string.CompareOrdinal(a.Part, b.Part);
        });

        return true;
    }
}
