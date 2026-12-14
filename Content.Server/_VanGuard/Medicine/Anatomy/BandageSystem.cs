using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.Medical;
using Robust.Shared.Prototypes;
using Content.Shared.Medical.Healing;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Makes bandages and tourniquets stop bleeding of the patient's selected part instead of
///     reducing a global bleed counter. The patient's targeting selection is the requested local
///     treatment zone; the healer's own targeting selection is for their attacks, not this action.
/// </summary>
public sealed partial class BandageSystem : EntitySystem
{
    [Dependency] private AnatomySystem _anatomy = default!;
    [Dependency] private AnatomyDamageSystem _damage = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedicalAnatomyComponent, HealingDoAfterEvent>(OnHealingApplied);
    }

    private void OnHealingApplied(Entity<MedicalAnatomyComponent> ent, ref HealingDoAfterEvent args)
    {
        if (args.Cancelled || args.Used is not { } used)
            return;

        if (!TryComp<HealingComponent>(used, out var healing) || healing.BloodlossModifier >= 0)
            return;

        if (!_anatomy.EnsureAnatomy(ent, out _))
            return;

        if (!TryResolveTreatmentPart(ent, out var organ))
            return;

        if (!TryComp<MedicalPartComponent>(organ, out var part))
            return;

        part.BleedRate = 0f;
        part.BleedSuppressed = true;
        Dirty(organ, part);
    }

    /// <summary>
    ///     Resolves the local treatment zone from the patient, not from the healer. An explicit
    ///     patient selection is authoritative: if it no longer names an attached part, the bandage
    ///     must not silently move to another limb. With no selection, the most damaged part is used.
    /// </summary>
    private bool TryResolveTreatmentPart(EntityUid patient, out EntityUid organ)
    {
        organ = default;

        if (TryComp<TargetingComponent>(patient, out var targeting)
            && targeting.Selected is { } selected)
        {
            if (targeting.Body is { } selectedBody && selectedBody != GetNetEntity(patient))
                return false;

            return _anatomy.TryGetPart(patient, selected, out organ);
        }

        if (!_damage.TryGetMostDamagedPart(patient, out var mostDamaged))
            return false;

        return _anatomy.TryGetPart(patient, mostDamaged, out organ);
    }
}
