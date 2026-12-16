using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._VanGuard.Mood;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Cuffs.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     Tracks a small set of obvious physical stressors that already have reliable state or
///     events in the engine: restraint, being on fire, and suffocation.
/// </summary>
public sealed partial class MoodHazardFactorSystem : EntitySystem
{
    [Dependency] private MoodSystem _mood = default!;

    private static readonly ProtoId<MoodCategoryPrototype> RestraintCategory = "VGMoodRestraint";
    private static readonly ProtoId<MoodCategoryPrototype> FireCategory = "VGMoodFire";
    private static readonly ProtoId<MoodCategoryPrototype> SuffocationCategory = "VGMoodSuffocation";

    private static readonly ProtoId<MoodEffectPrototype> RestraintEffect = "VGMoodRestrained";
    private static readonly ProtoId<MoodEffectPrototype> FireEffect = "VGMoodOnFire";
    private static readonly ProtoId<MoodEffectPrototype> SuffocationEffect = "VGMoodSuffocating";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MoodComponent, CuffedStateChangeEvent>(OnCuffStateChanged);
        SubscribeLocalEvent<MoodComponent, EntInsertedIntoContainerMessage>(OnCuffInserted);
        SubscribeLocalEvent<MoodComponent, EntRemovedFromContainerMessage>(OnCuffRemoved);
        SubscribeLocalEvent<CuffableComponent, ComponentShutdown>(OnCuffShutdown);

        SubscribeLocalEvent<MoodComponent, IgnitedEvent>(OnIgnited);
        SubscribeLocalEvent<MoodComponent, ExtinguishedEvent>(OnExtinguished);
        SubscribeLocalEvent<FlammableComponent, ComponentShutdown>(OnFlammableShutdown);

        SubscribeLocalEvent<MoodComponent, SuffocationEvent>(OnSuffocation);
        SubscribeLocalEvent<MoodComponent, StopSuffocatingEvent>(OnStopSuffocating);
        SubscribeLocalEvent<RespiratorComponent, ComponentShutdown>(OnRespiratorShutdown);

        SubscribeLocalEvent<MoodReevaluateEvent>(OnReevaluate);
    }

    private void OnCuffStateChanged(Entity<MoodComponent> entity, ref CuffedStateChangeEvent args)
    {
        ReevaluateRestraint(entity.Owner);
    }

    private void OnCuffInserted(Entity<MoodComponent> entity, ref EntInsertedIntoContainerMessage args)
    {
        if (TryComp<CuffableComponent>(entity, out var cuffs) && args.Container == cuffs.Container)
            ReevaluateRestraint(entity.Owner);
    }

    private void OnCuffRemoved(Entity<MoodComponent> entity, ref EntRemovedFromContainerMessage args)
    {
        if (TryComp<CuffableComponent>(entity, out var cuffs) && args.Container == cuffs.Container)
            ReevaluateRestraint(entity.Owner);
    }

    private void OnCuffShutdown(Entity<CuffableComponent> entity, ref ComponentShutdown args)
    {
        SetRestraint(entity.Owner, false);
    }

    private void OnIgnited(Entity<MoodComponent> entity, ref IgnitedEvent args)
    {
        SetFire(entity.Owner, true);
    }

    private void OnExtinguished(Entity<MoodComponent> entity, ref ExtinguishedEvent args)
    {
        SetFire(entity.Owner, false);
    }

    private void OnFlammableShutdown(Entity<FlammableComponent> entity, ref ComponentShutdown args)
    {
        SetFire(entity.Owner, false);
    }

    private void OnSuffocation(Entity<MoodComponent> entity, ref SuffocationEvent args)
    {
        SetSuffocation(entity.Owner, true);
    }

    private void OnStopSuffocating(Entity<MoodComponent> entity, ref StopSuffocatingEvent args)
    {
        SetSuffocation(entity.Owner, false);
    }

    private void OnRespiratorShutdown(Entity<RespiratorComponent> entity, ref ComponentShutdown args)
    {
        SetSuffocation(entity.Owner, false);
    }

    private void OnReevaluate(MoodReevaluateEvent args)
    {
        ReevaluateRestraint(args.Target);
        SetFire(args.Target,
            TryComp<FlammableComponent>(args.Target, out var flammable) && flammable.OnFire);
        SetSuffocation(args.Target,
            TryComp<RespiratorComponent>(args.Target, out var respirator) &&
            respirator.SuffocationCycles >= respirator.SuffocationCycleThreshold);
    }

    private void ReevaluateRestraint(EntityUid uid)
    {
        SetRestraint(
            uid,
            TryComp<CuffableComponent>(uid, out var cuffs) &&
            cuffs.Container != null &&
            cuffs.CuffedHandCount > 0);
    }

    private void SetRestraint(EntityUid uid, bool restrained)
    {
        if (!restrained)
        {
            RemoveEffect(uid, RestraintEffect);
            return;
        }

        _mood.TryAddEffect(uid, RestraintEffect);
    }

    private void SetFire(EntityUid uid, bool onFire)
    {
        if (!onFire)
        {
            RemoveEffect(uid, FireEffect);
            return;
        }

        _mood.TryAddEffect(uid, FireEffect);
    }

    private void SetSuffocation(EntityUid uid, bool suffocating)
    {
        if (!suffocating)
        {
            RemoveEffect(uid, SuffocationEffect);
            return;
        }

        _mood.TryAddEffect(uid, SuffocationEffect);
    }

    private void RemoveEffect(EntityUid uid, ProtoId<MoodEffectPrototype> effect)
    {
        _mood.RemoveEffect(uid, effect);
    }
}
