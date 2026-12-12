using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.Medical;
using Robust.Shared.Prototypes;
using Content.Shared.Medical.Healing;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Makes bandages and tourniquets stop bleeding of the part they were applied to instead of
///     reducing a global bleed counter.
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

        ProtoId<AnatomyPartPrototype>? target = null;

        if (TryComp<TargetingComponent>(args.User, out var targeting)
            && targeting.Selected is { } selected
            && _anatomy.TryGetPart(ent, selected, out var selectedOrgan)
            && TryComp<MedicalPartComponent>(selectedOrgan, out var selectedPart))
        {
            target = selectedPart.Part;
        }
        else if (_damage.TryGetMostDamagedPart(ent, out var mostDamaged))
        {
            target = mostDamaged;
        }

        if (target is not { } partId || !_anatomy.TryGetPart(ent, partId, out var organ))
            return;

        if (!TryComp<MedicalPartComponent>(organ, out var part))
            return;

        part.BleedRate = 0f;
        part.BleedSuppressed = true;
        Dirty(organ, part);
    }
}
