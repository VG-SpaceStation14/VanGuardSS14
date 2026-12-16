using Content.Shared._VanGuard.Mood;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     Reads the existing damage aggregate and maps broad injury bands to mood. It never
///     modifies damage, thresholds, limbs, surgery or targeting.
/// </summary>
public sealed partial class MoodHealthFactorSystem : EntitySystem
{
    [Dependency] private MoodSystem _mood = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;

    private static readonly ProtoId<MoodCategoryPrototype> HealthCategory = "VGMoodHealth";
    private static readonly ProtoId<MoodEffectPrototype> LightEffect = "VGMoodHealthLight";
    private static readonly ProtoId<MoodEffectPrototype> SevereEffect = "VGMoodHealthSevere";
    private static readonly ProtoId<MoodEffectPrototype> HeavyEffect = "VGMoodHealthHeavy";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MoodComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<DamageableComponent, ComponentShutdown>(OnDamageShutdown);
        SubscribeLocalEvent<MobThresholdsComponent, ComponentRemove>(OnThresholdRemoved);
        SubscribeLocalEvent<MoodReevaluateEvent>(OnReevaluate);
    }

    private void OnDamageChanged(Entity<MoodComponent> entity, ref DamageChangedEvent args)
    {
        Reevaluate(entity.Owner);
    }

    private void OnDamageShutdown(Entity<DamageableComponent> entity, ref ComponentShutdown args)
    {
        SetCategoryEffect(entity.Owner, null);
    }

    private void OnThresholdRemoved(Entity<MobThresholdsComponent> entity, ref ComponentRemove args)
    {
        SetCategoryEffect(entity.Owner, null);
    }

    private void OnReevaluate(MoodReevaluateEvent args)
    {
        Reevaluate(args.Target);
    }

    private void Reevaluate(EntityUid uid)
    {
        if (!HasComp<MoodComponent>(uid))
            return;

        if (!TryComp<DamageableComponent>(uid, out var damageable) ||
            !TryComp<MobThresholdsComponent>(uid, out var thresholds) ||
            !_thresholds.TryGetPercentageForState(
                uid,
                MobState.Critical,
                _damageable.GetTotalDamage((uid, damageable)),
                out var percentage,
                thresholds) ||
            percentage == null)
        {
            SetCategoryEffect(uid, null);
            return;
        }

        var injury = percentage.Value.Float();
        var current = _mood.GetActiveEffect(uid, HealthCategory);
        var target = GetTargetEffect(injury, current);
        SetCategoryEffect(uid, target);
    }

    /// <summary>
    ///     Uses a wider threshold when leaving a worse band than when entering it. This keeps
    ///     small damage or healing changes from flapping between descriptions.
    /// </summary>
    private static ProtoId<MoodEffectPrototype>? GetTargetEffect(
        float injury,
        ProtoId<MoodEffectPrototype>? current)
    {
        if (injury >= 0.65f || (current == HeavyEffect && injury >= 0.55f))
            return HeavyEffect;

        if (injury >= 0.35f || (current == SevereEffect && injury >= 0.25f))
            return SevereEffect;

        if (injury >= 0.10f || (current == LightEffect && injury >= 0.05f))
            return LightEffect;

        return null;
    }

    private void SetCategoryEffect(EntityUid uid, ProtoId<MoodEffectPrototype>? target)
    {
        var current = _mood.GetActiveEffect(uid, HealthCategory);
        if (current == target)
            return;

        if (target is { } effect)
            _mood.TryAddEffect(uid, effect);
        else if (current is { } active)
            _mood.RemoveEffect(uid, active);
    }
}
