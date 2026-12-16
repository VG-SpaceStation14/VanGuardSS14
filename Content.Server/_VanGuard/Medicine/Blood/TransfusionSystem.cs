using Content.Shared._VanGuard.Medicine.Blood;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Medicine.Blood;

/// <summary>
///     Handles transfusing a blood pack into a patient, including compatibility reactions.
/// </summary>
public sealed partial class TransfusionSystem : EntitySystem
{
    [Dependency] private BloodTypeSystem _blood = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BloodPackComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<BloodPackComponent, BloodTransfusionDoAfterEvent>(OnDoAfter);
    }

    private void OnAfterInteract(Entity<BloodPackComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target || !args.CanReach)
            return;

        if (!HasComp<BloodstreamComponent>(target))
            return;

        if (ent.Comp.Remaining <= 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-blood-pack-empty"), ent, args.User);
            return;
        }

        if (_blood.EnsureType(target) is null)
        {
            _popup.PopupEntity(Loc.GetString("vg-blood-incompatible"), target, args.User);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay,
            new BloodTransfusionDoAfterEvent(), ent, target: target, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 2f,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        args.Handled = true;
    }

    private void OnDoAfter(Entity<BloodPackComponent> ent, ref BloodTransfusionDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (args.Target is not { } target || !TryComp<BloodstreamComponent>(target, out var bloodstream))
            return;

        if (ent.Comp.Remaining <= 0)
            return;

        args.Handled = true;

        var amount = FixedPoint2.Min(ent.Comp.TransferAmount, ent.Comp.Remaining);
        var compatible = _blood.CanTransfuse(target, ent.Comp.BloodType);

        // The blood enters the patient either way; the body reacts to an incompatible type.
        _bloodstream.TryModifyBloodLevel(target, amount);

        if (!compatible)
        {
            var toxin = _blood.GetMismatchToxin(ent.Comp.BloodType, amount.Float());
            var poison = new ProtoId<DamageTypePrototype>("Poison");
            var damage = new DamageSpecifier(_proto.Index(poison), FixedPoint2.New(toxin));
            _damageable.TryChangeDamage(target, damage, origin: args.User);
            _popup.PopupEntity(Loc.GetString("vg-blood-incompatible"), target, args.User, PopupType.MediumCaution);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("vg-blood-transfused", ("amount", amount.Int())), target, args.User);
        }

        ent.Comp.Remaining -= amount;
        Dirty(ent, ent.Comp);

        var ev = new BloodTransfusedEvent(target, ent.Comp.BloodType, amount, compatible);
        RaiseLocalEvent(target, ref ev);

        if (ent.Comp.Remaining <= 0)
            QueueDel(ent);
    }
}
