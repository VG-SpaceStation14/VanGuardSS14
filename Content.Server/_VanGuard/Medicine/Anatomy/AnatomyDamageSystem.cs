using System.Linq;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Rejuvenate;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Routes incoming damage into body parts and keeps the body damage pool in sync with the sum
///     of part damage.
/// </summary>
/// <remarks>
///     The body's <see cref="DamageableComponent"/> remains the single numeric accumulator used by
///     mob thresholds, bleeding and cloning. Parts store how that accumulator is distributed. The
///     pipeline itself is untouched: damage still goes through damage modifiers, armor and
///     universal multipliers. This system only annotates the hit with a part before the pipeline
///     runs and attributes the resulting delta to that part afterwards.
/// </remarks>
public sealed partial class AnatomyDamageSystem : EntitySystem
{
    [Dependency] private AnatomySystem _anatomy = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;

    // Nested damage calls are possible (a damage handler can deal damage again), so pending
    // attributions are a stack rather than a single slot.
    private readonly Dictionary<EntityUid, Stack<ProtoId<AnatomyPartPrototype>>> _pending = new();
    private readonly Dictionary<EntityUid, ProtoId<AnatomyPartPrototype>> _explicit = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedicalAnatomyComponent, BeforeDamageChangedEvent>(OnBeforeDamage);
#pragma warning disable CS0618
        SubscribeLocalEvent<MedicalAnatomyComponent, DamageChangedEvent>(OnDamageChanged);
#pragma warning restore CS0618
        SubscribeLocalEvent<MedicalAnatomyComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<MedicalAnatomyComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<MedicalAnatomyComponent> ent, ref ComponentShutdown args)
    {
        _pending.Remove(ent);
        _explicit.Remove(ent);
    }

    private void OnBeforeDamage(Entity<MedicalAnatomyComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!_anatomy.EnsureAnatomy(ent, out _))
            return;

        var profile = _anatomy.GetProfile(ent);
        if (profile == null)
            return;

        var healing = !args.Damage.AnyPositive();
        var partId = ResolvePart(ent, profile, args.Origin, healing);
        if (partId is not { } id)
        {
            _pending.Remove(ent);
            return;
        }

        if (!_anatomy.TryGetPart(ent, id, out var organ) || !TryComp<MedicalPartComponent>(organ, out var part))
        {
            _pending.Remove(ent);
            return;
        }

        var proto = _proto.Index(part.Part);
        var multiplier = args.Damage.AnyPositive() ? proto.DamageMultiplier : 1f;
        args.Damage = AnatomyData.ScaleLocalized(args.Damage, profile, multiplier);

        if (healing)
        {
            // SS13 brute packs only heal the limb they are applied to; excess is wasted instead of
            // being converted into free healing for the rest of the body.
            var localized = AnatomyData.FilterLocalized(args.Damage, profile);
            foreach (var (type, value) in localized.DamageDict.ToArray())
            {
                if (value >= 0)
                    continue;

                var available = part.Damage.DamageDict.GetValueOrDefault(type)
                                + ent.Comp.Unattributed.DamageDict.GetValueOrDefault(type);
                var clamped = -FixedPoint2.Min(-value, available);
                args.Damage.DamageDict[type] = clamped;
            }
        }

        if (!_pending.TryGetValue(ent, out var stack))
            _pending[ent] = stack = new Stack<ProtoId<AnatomyPartPrototype>>();

        stack.Push(part.Part);
    }

    private void OnDamageChanged(Entity<MedicalAnatomyComponent> ent, ref DamageChangedEvent args)
    {
        if (!_anatomy.EnsureAnatomy(ent, out var anatomy))
            return;

        var profile = anatomy.Profile is { } profileId ? _proto.Index(profileId) : null;
        if (profile == null)
            return;

        if (args.DamageDelta is not { } delta)
        {
            Reconcile(ent, anatomy, profile);
            return;
        }

        var localized = AnatomyData.FilterLocalized(delta, profile);
        if (localized.GetTotal() == 0)
            return;

        ProtoId<AnatomyPartPrototype>? pending = null;
        if (_pending.TryGetValue(ent, out var pendingStack) && pendingStack.Count > 0)
            pending = pendingStack.Pop();

        if (pending is { } partId
            && _anatomy.TryGetPart(ent, partId, out var organ)
            && TryComp<MedicalPartComponent>(organ, out var part))
        {
            ApplyPartDelta(ent, organ, part, localized, profile, anatomy);
            return;
        }

        anatomy.Unattributed = anatomy.Unattributed + localized;
        AnatomyData.ClampNonNegative(anatomy.Unattributed);
        Dirty(ent, anatomy);
    }

    private void ApplyPartDelta(
        EntityUid body,
        EntityUid organ,
        MedicalPartComponent part,
        DamageSpecifier delta,
        AnatomyProfilePrototype profile,
        MedicalAnatomyComponent anatomy)
    {
        var proto = _proto.Index(part.Part);

        // Apply only what the part can actually absorb. If a heal exceeds the part's damage, the
        // remainder is removed from unattributed damage so that body and parts never disagree.
        var applied = new DamageSpecifier();
        foreach (var (type, value) in delta.DamageDict)
        {
            if (value == 0)
                continue;

            var old = part.Damage.DamageDict.GetValueOrDefault(type);
            var target = Math.Max(0f, (old + value).Float());
            applied.DamageDict[type] = FixedPoint2.New(target) - old;
        }

        part.Damage = part.Damage + applied;

        var leftover = delta - applied;
        if (leftover.GetTotal() != 0)
        {
            anatomy.Unattributed = anatomy.Unattributed + leftover;
            AnatomyData.ClampNonNegative(anatomy.Unattributed);
            Dirty(body, anatomy);
        }

        var total = part.Damage.GetTotal().Float();
        part.Integrity = Math.Max(0f, proto.MaxIntegrity - total);

        if (applied.AnyPositive())
        {
            if (proto.Bleedable)
                part.BleedRate += ComputeBleed(applied, profile);

            // A fresh wound reopens a bandaged part.
            part.BleedSuppressed = false;
        }
        else if (total <= 0f)
        {
            part.BleedRate = 0f;
        }

        var blunt = delta.DamageDict.GetValueOrDefault(new ProtoId<DamageTypePrototype>("Blunt"));
        if (blunt > 0
            && !part.Fractured
            && part.Damage.DamageDict.GetValueOrDefault(new ProtoId<DamageTypePrototype>("Blunt")) >= 20)
        {
            part.Fractured = true;
            Dirty(organ, part);
        }

        Dirty(organ, part);

        // SS13-like dismemberment: a limb must already be destroyed (zero integrity) and the
        // damage must be sharp. Even then it is a chance, so a knife fight does not reliably
        // tear arms off; surgical amputation is the guaranteed way.
        var sharp = delta.DamageDict.GetValueOrDefault(new ProtoId<DamageTypePrototype>("Slash")) > 0
                    || delta.DamageDict.GetValueOrDefault(new ProtoId<DamageTypePrototype>("Piercing")) > 0;

        if (!part.Severed
            && proto.Severable
            && sharp
            && total >= proto.MaxIntegrity
            && _random.Prob(proto.DismemberChance))
        {
            _anatomy.SeverPart(body, organ, anatomy, part);
            return;
        }

        var ev = new PartDamageChangedEvent(body, organ, part.Part, delta);
        RaiseLocalEvent(body, ref ev);
    }

    private float ComputeBleed(DamageSpecifier delta, AnatomyProfilePrototype profile)
    {
        var bleed = 0f;
        foreach (var (type, value) in delta.DamageDict)
        {
            if (value <= 0)
                continue;

            if (profile.BleedPerDamage.TryGetValue(type, out var coefficient))
                bleed += value.Float() * coefficient;
        }

        return bleed;
    }

    private ProtoId<AnatomyPartPrototype>? ResolvePart(
        EntityUid body,
        AnatomyProfilePrototype profile,
        EntityUid? origin,
        bool healing)
    {
        if (_explicit.TryGetValue(body, out var explicitPart))
            return ResolveWithFallback(body, explicitPart) ?? explicitPart;

        if (origin is { } originUid
            && TryComp<TargetingComponent>(originUid, out var targeting)
            && targeting.Selected is { } selected)
        {
            var resolved = ResolveWithFallback(body, selected);
            if (resolved is { } valid)
                return valid;
        }

        if (healing)
        {
            var damaged = GetMostDamagedPart(body);
            if (damaged is { } damagedPart)
                return damagedPart;
        }

        return PickWeighted(body, profile) ?? profile.DefaultPart;
    }

    private ProtoId<AnatomyPartPrototype>? ResolveWithFallback(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (_anatomy.TryGetPart(body, part, out _))
            return part;

        var proto = _proto.Index(part);
        var seen = new HashSet<ProtoId<AnatomyPartPrototype>>();

        while (true)
        {
            if (!seen.Add(part))
                return null;

            if (proto.Fallback is { } fallback)
            {
                if (_anatomy.TryGetPart(body, fallback, out _))
                    return fallback;

                proto = _proto.Index(fallback);
                part = fallback;
                continue;
            }

            if (proto.Parent is { } parent)
            {
                if (_anatomy.TryGetPart(body, parent, out _))
                    return parent;

                proto = _proto.Index(parent);
                part = parent;
                continue;
            }

            return null;
        }
    }

    private ProtoId<AnatomyPartPrototype>? PickWeighted(EntityUid body, AnatomyProfilePrototype profile)
    {
        var candidates = new List<(ProtoId<AnatomyPartPrototype> Part, int Weight)>();
        var total = 0;

        foreach (var (part, _, comp) in _anatomy.EnumerateParts(body))
        {
            if (comp.Severed)
                continue;

            var weight = _proto.Index(part).HitWeight;
            if (weight <= 0)
                continue;

            candidates.Add((part, weight));
            total += weight;
        }

        if (total <= 0)
            return null;

        var roll = _random.Next(total);
        foreach (var (part, weight) in candidates)
        {
            roll -= weight;
            if (roll < 0)
                return part;
        }

        return candidates[^1].Part;
    }

    private ProtoId<AnatomyPartPrototype>? GetMostDamagedPart(EntityUid body)
    {
        ProtoId<AnatomyPartPrototype>? best = null;
        var bestDamage = 0f;

        foreach (var (part, _, comp) in _anatomy.EnumerateParts(body))
        {
            if (comp.Severed)
                continue;

            var damage = comp.Damage.GetTotal().Float();
            if (damage <= bestDamage)
                continue;

            bestDamage = damage;
            best = part;
        }

        return best;
    }

    private DamageSpecifier SumParts(MedicalAnatomyComponent anatomy)
    {
        var sum = new DamageSpecifier();
        foreach (var organ in anatomy.Parts.Values)
        {
            if (!TryComp<MedicalPartComponent>(organ, out var part) || part.Severed)
                continue;

            sum = sum + part.Damage;
        }

        return sum;
    }

    /// <summary>
    ///     Forces the body damage and the sum of part damage to agree. Runs after direct writes to
    ///     <see cref="DamageableComponent"/> (admin commands, cloning, rejuvenation).
    /// </summary>
    public void Reconcile(EntityUid body, MedicalAnatomyComponent anatomy, AnatomyProfilePrototype profile)
    {
        if (!TryComp<DamageableComponent>(body, out var damageable))
            return;

        #pragma warning disable CS0618
        var bodyLocalized = AnatomyData.FilterLocalized(_damageable.GetAllDamage((body, damageable)), profile);
#pragma warning restore CS0618
        var parts = SumParts(anatomy);
        var remaining = bodyLocalized - parts - anatomy.Unattributed;

        var changed = false;
        foreach (var type in remaining.DamageDict.Keys.ToArray())
        {
            var value = remaining.DamageDict[type];
            if (value >= 0)
            {
                if (value > 0)
                    changed = true;

                continue;
            }

            // The body has less damage than the parts claim: drain the difference from parts.
            var toRemove = -value;
            foreach (var organ in anatomy.Parts.Values.ToArray())
            {
                if (toRemove <= 0)
                    break;

                if (!TryComp<MedicalPartComponent>(organ, out var part) || part.Severed)
                    continue;

                if (!part.Damage.DamageDict.TryGetValue(type, out var partValue) || partValue <= 0)
                    continue;

                var remove = Math.Min(partValue.Float(), toRemove.Float());
                part.Damage.DamageDict[type] = FixedPoint2.New(Math.Max(0f, partValue.Float() - remove));
                toRemove -= remove;

                var proto = _proto.Index(part.Part);
                part.Integrity = Math.Max(0f, proto.MaxIntegrity - part.Damage.GetTotal().Float());
                Dirty(organ, part);
                changed = true;
            }

            remaining.DamageDict[type] = 0;
        }

        anatomy.Unattributed = anatomy.Unattributed + remaining;
        AnatomyData.ClampNonNegative(anatomy.Unattributed);

        if (changed)
            Dirty(body, anatomy);
    }

    private void OnRejuvenate(Entity<MedicalAnatomyComponent> ent, ref RejuvenateEvent args)
    {
        if (!_anatomy.EnsureAnatomy(ent, out var anatomy))
            return;

        foreach (var organ in anatomy.Parts.Values.ToArray())
        {
            if (!TryComp<MedicalPartComponent>(organ, out var part))
                continue;

            part.Damage = new DamageSpecifier();
            part.BleedRate = 0f;
            part.BleedSuppressed = false;
            part.SurgeryState = SurgeryStateFlags.None;
            var proto = _proto.Index(part.Part);
            part.Integrity = proto.MaxIntegrity;
            part.MaxIntegrity = proto.MaxIntegrity;
            Dirty(organ, part);
        }

        anatomy.Unattributed = new DamageSpecifier();
        Dirty(ent, anatomy);
    }

    /// <summary>
    ///     Applies damage to a specific part. The damage still travels through the regular damage
    ///     pipeline, so armor and resistances apply.
    /// </summary>
    public bool TryChangePartDamage(
        EntityUid body,
        ProtoId<AnatomyPartPrototype> part,
        DamageSpecifier damage,
        EntityUid? origin = null,
        bool ignoreResistances = false)
    {
        if (!_anatomy.TryGetPart(body, part, out _))
            return false;

        _explicit[body] = part;
        try
        {
            return _damageable.TryChangeDamage(body, damage, ignoreResistances: ignoreResistances, origin: origin);
        }
        finally
        {
            _explicit.Remove(body);
        }
    }

    /// <summary>
    ///     Heals a specific part. Convenience wrapper over <see cref="TryChangePartDamage"/>.
    /// </summary>
    public bool TryHealPart(EntityUid body, ProtoId<AnatomyPartPrototype> part, DamageSpecifier heal, EntityUid? origin = null)
    {
        return TryChangePartDamage(body, part, -heal);
    }

    /// <summary>
    ///     Heals every attached part. Used by the torso-wide tending operations.
    /// </summary>
    public bool TryHealAllParts(EntityUid body, DamageSpecifier heal)
    {
        if (!_anatomy.EnsureAnatomy(body, out _))
            return false;

        var healed = false;
        foreach (var (partId, _, part) in _anatomy.EnumerateParts(body))
        {
            if (part.Damage.GetTotal() <= 0)
                continue;

            // The caller passes negative damage (a heal), matching the data-driven values.
            if (TryChangePartDamage(body, partId, heal))
                healed = true;
        }

        return healed;
    }

    /// <summary>
    ///     Returns the most damaged attached part, used as a default target for healing.
    /// </summary>
    public bool TryGetMostDamagedPart(EntityUid body, out ProtoId<AnatomyPartPrototype> part)
    {
        var result = GetMostDamagedPart(body);
        part = result ?? default;
        return result is not null;
    }

    public float GetPartIntegrity(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (!_anatomy.TryGetPart(body, part, out var organ) || !TryComp<MedicalPartComponent>(organ, out var comp))
            return 0f;

        return comp.Integrity;
    }
}
