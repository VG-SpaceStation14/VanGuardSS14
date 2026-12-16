using Content.Shared._VanGuard.Mood;
using Content.Shared.Mobs;
using Content.Shared.Rejuvenate;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     Server-authoritative mood aggregate. It owns active effect entries, the value and the
///     band, but deliberately does not know about hunger, health, interactions or movement.
///     Those are separate systems that call the API below.
/// </summary>
public sealed partial class MoodSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly TimeSpan ExpiryCheckInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextExpiryCheck;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MoodComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MoodComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MoodComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<MoodModifierComponent, ComponentStartup>(OnModifierStartup);
        SubscribeLocalEvent<MoodModifierComponent, ComponentShutdown>(OnModifierShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextExpiryCheck)
            return;

        _nextExpiryCheck = _timing.CurTime + ExpiryCheckInterval;

        var query = EntityQueryEnumerator<MoodComponent>();
        while (query.MoveNext(out var owner, out var mood))
        {
            if (!mood.IsInitialized || mood.Effects.Count == 0)
                continue;

            var now = _timing.CurTime;
            List<ProtoId<MoodCategoryPrototype>>? expired = null;

            foreach (var (category, entry) in mood.Effects)
            {
                if (entry.ExpiresAt is { } expiresAt && expiresAt <= now)
                {
                    expired ??= new List<ProtoId<MoodCategoryPrototype>>();
                    expired.Add(category);
                }
            }

            if (expired == null)
                continue;

            var oldBand = mood.CurrentBand;
            foreach (var category in expired)
            {
                mood.Effects.Remove(category);
            }

            Recalculate((owner, mood), oldBand);
        }
    }

    /// <summary>
    ///     Adds or refreshes an effect. Returning false means the effect could not be added
    ///     (no mood component, unknown prototype, etc.).
    /// </summary>
    public bool TryAddEffect(
        EntityUid uid,
        ProtoId<MoodEffectPrototype> effect,
        float scale = 1f,
        TimeSpan? duration = null)
    {
        if (!TryComp<MoodComponent>(uid, out var mood) || !mood.IsInitialized)
            return false;

        if (!_prototypes.TryIndex(effect, out var prototype))
        {
            Log.Warning($"Tried to add unknown mood effect '{effect}' to {ToPrettyString(uid)}.");
            return false;
        }

        if (!_prototypes.HasIndex<MoodCategoryPrototype>(prototype.Category))
        {
            Log.Warning($"Mood effect '{effect}' references unknown category '{prototype.Category}'.");
            return false;
        }

        var timeout = duration ?? prototype.Timeout;
        TimeSpan? expiresAt = timeout > TimeSpan.Zero ? _timing.CurTime + timeout : null;

        if (mood.Effects.TryGetValue(prototype.Category, out var existing) &&
            existing.Effect == effect)
        {
            // Refreshing the timer of an already active effect must not create a duplicate.
            if (existing.Scale == scale && existing.ExpiresAt == expiresAt)
                return false;

            existing.Scale = scale;
            existing.ExpiresAt = expiresAt;
        }
        else
        {
            mood.Effects[prototype.Category] = new MoodEffectEntry
            {
                Effect = effect,
                Scale = scale,
                ExpiresAt = expiresAt,
            };
        }

        var oldBand = mood.CurrentBand;
        Recalculate((uid, mood), oldBand);
        return true;
    }

    /// <summary>
    ///     Removes the active effect only when it is still the effect identified by
    ///     <paramref name="effect"/> in its category. A replaced effect therefore cannot be
    ///     removed by the source that originally added it.
    /// </summary>
    public bool RemoveEffect(EntityUid uid, ProtoId<MoodEffectPrototype> effect)
    {
        if (!TryComp<MoodComponent>(uid, out var mood) || !mood.IsInitialized)
            return false;

        if (!_prototypes.TryIndex(effect, out var prototype))
            return false;

        if (!mood.Effects.TryGetValue(prototype.Category, out var active) || active.Effect != effect)
            return false;

        var oldBand = mood.CurrentBand;
        mood.Effects.Remove(prototype.Category);
        Recalculate((uid, mood), oldBand);
        return true;
    }

    public bool RemoveCategory(EntityUid uid, ProtoId<MoodCategoryPrototype> category)
    {
        if (!TryComp<MoodComponent>(uid, out var mood) || !mood.IsInitialized)
            return false;

        if (!mood.Effects.ContainsKey(category))
            return false;

        var oldBand = mood.CurrentBand;
        mood.Effects.Remove(category);
        Recalculate((uid, mood), oldBand);
        return true;
    }

    public ProtoId<MoodEffectPrototype>? GetActiveEffect(
        EntityUid uid,
        ProtoId<MoodCategoryPrototype> category)
    {
        if (!TryComp<MoodComponent>(uid, out var mood))
            return null;

        return mood.Effects.TryGetValue(category, out var entry) ? entry.Effect : (ProtoId<MoodEffectPrototype>?) null;
    }

    public bool TryGetProfile(Entity<MoodComponent> entity, out MoodProfilePrototype? profile)
    {
        if (!_prototypes.TryIndex(entity.Comp.Profile, out profile))
            return false;

        return true;
    }

    public bool TryGetCurrentBand(Entity<MoodComponent> entity, out MoodBandDefinition? band)
    {
        band = null;
        if (!TryGetProfile(entity, out var profile) || profile == null)
            return false;

        if (entity.Comp.CurrentBand < 0 || entity.Comp.CurrentBand >= profile.Bands.Count)
            return false;

        band = profile.Bands[entity.Comp.CurrentBand];
        return true;
    }

    public List<MoodEffectInfo> GetVisibleEffects(Entity<MoodComponent> entity)
    {
        var result = new List<MoodEffectInfo>();

        if (!entity.Comp.IsInitialized)
            return result;

        var now = _timing.CurTime;
        foreach (var entry in entity.Comp.Effects.Values)
        {
            if (!_prototypes.TryIndex(entry.Effect, out var prototype) || prototype.Hidden)
                continue;

            TimeSpan? remaining = entry.ExpiresAt is { } expiresAt && expiresAt > now
                ? expiresAt - now
                : null;

            result.Add(new MoodEffectInfo(
                entry.Effect,
                GetContribution(entity.Owner, entry),
                remaining));
        }

        return result;
    }

    private void OnMapInit(Entity<MoodComponent> entity, ref MapInitEvent args)
    {
        if (!_prototypes.TryIndex(entity.Comp.Profile, out var profile))
        {
            Log.Error($"Mood component on {ToPrettyString(entity.Owner)} has unknown profile '{entity.Comp.Profile}'.");
            return;
        }

        var baseline = Math.Clamp(profile.Baseline, profile.Minimum, profile.Maximum);
        entity.Comp.CurrentValue = baseline;
        entity.Comp.CurrentBand = profile.GetBandIndex(baseline);
        entity.Comp.IsInitialized = true;

        RaiseLocalEvent(entity.Owner, new MoodReevaluateEvent(entity.Owner), broadcast: true);

        // Factor adapters may have already changed the value while re-evaluating. Always emit
        // one final state after initialization so the alert and chat breakdown see the resolved band.
        Recalculate(entity, profile.GetBandIndex(baseline), forceBandEvent: true);
    }

    private void OnShutdown(Entity<MoodComponent> entity, ref ComponentShutdown args)
    {
        entity.Comp.IsInitialized = false;
        entity.Comp.Effects.Clear();
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.OldMobState != MobState.Dead ||
            args.NewMobState == MobState.Dead ||
            !TryComp<MoodComponent>(args.Target, out var mood))
        {
            return;
        }

        ResetMood((args.Target, mood));
    }

    private void OnRejuvenate(Entity<MoodComponent> entity, ref RejuvenateEvent args)
    {
        ResetMood(entity);
    }

    private void ResetMood(Entity<MoodComponent> entity)
    {
        if (!entity.Comp.IsInitialized)
            return;

        var oldBand = entity.Comp.CurrentBand;
        entity.Comp.Effects.Clear();

        if (!_prototypes.TryIndex(entity.Comp.Profile, out var profile))
            return;

        entity.Comp.CurrentValue = Math.Clamp(profile.Baseline, profile.Minimum, profile.Maximum);
        entity.Comp.CurrentBand = profile.GetBandIndex(entity.Comp.CurrentValue);
        RaiseLocalEvent(entity.Owner, new MoodReevaluateEvent(entity.Owner), broadcast: true);
        Recalculate(entity, oldBand, forceBandEvent: true);
    }

    private void OnModifierStartup(Entity<MoodModifierComponent> entity, ref ComponentStartup args)
    {
        RecalculateForModifierChange(entity.Owner);
    }

    private void OnModifierShutdown(Entity<MoodModifierComponent> entity, ref ComponentShutdown args)
    {
        RecalculateForModifierChange(entity.Owner);
    }

    private void RecalculateForModifierChange(EntityUid uid)
    {
        if (!TryComp<MoodComponent>(uid, out var mood) || !mood.IsInitialized)
            return;

        var oldBand = mood.CurrentBand;
        Recalculate((uid, mood), oldBand);
    }

    private void Recalculate(
        Entity<MoodComponent> entity,
        int oldBand,
        bool forceBandEvent = false)
    {
        if (!_prototypes.TryIndex(entity.Comp.Profile, out var profile))
            return;

        var value = profile.Baseline;
        foreach (var entry in entity.Comp.Effects.Values)
        {
            value += GetContribution(entity.Owner, entry);
        }

        value = Math.Clamp(value, profile.Minimum, profile.Maximum);
        var newBand = profile.GetBandIndex(value);

        entity.Comp.CurrentValue = value;
        entity.Comp.CurrentBand = newBand;

        if (forceBandEvent || oldBand != newBand)
            RaiseLocalEvent(entity.Owner, new MoodBandChangedEvent(entity.Owner, oldBand, newBand), broadcast: true);
    }

    private float GetContribution(EntityUid uid, MoodEffectEntry entry)
    {
        if (!_prototypes.TryIndex(entry.Effect, out var prototype))
            return 0f;

        var value = prototype.MoodChange * entry.Scale;

        if (TryComp<MoodModifierComponent>(uid, out var modifier))
        {
            if (value > 0f)
                value *= modifier.PositiveMultiplier;
            else if (value < 0f)
                value *= modifier.NegativeMultiplier;
        }

        return value;
    }
}


/// <summary>
///     One visible contribution prepared for the chat breakdown. Hidden effects are filtered
///     out before this snapshot is created.
/// </summary>
public readonly record struct MoodEffectInfo(
    ProtoId<MoodEffectPrototype> Effect,
    float Contribution,
    TimeSpan? Remaining);
