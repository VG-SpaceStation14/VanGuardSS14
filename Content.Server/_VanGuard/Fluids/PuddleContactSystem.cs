using System.Linq;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Standing;
using Content.Shared.StepTrigger.Components;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Fluids;

/// <summary>
/// Turns contact with liquid on the floor into the matching body state: water wets, everything else
/// stains.
/// </summary>
/// <remarks>
/// Contact is taken from several places so that any way of touching the liquid counts: stepping on
/// it, moving through it, entering its physical overlap (walking or falling in) and standing on a
/// liquid tile. All paths share one short cooldown, so one step cannot apply its effect twice.
///
/// The rule is deliberately simple: a liquid that is mostly water wets, any other liquid stains the
/// body with its reagent colour and stains the shoes that walked into it. Standing in a dirty liquid
/// keeps adding a small amount over time, so a brief step is a light stain while a long stay becomes
/// a serious one.
/// </remarks>
public sealed partial class PuddleContactSystem : EntitySystem
{
    /// <summary>
    /// Reagents that count as water for the wet/stain decision.
    /// </summary>
    public static readonly ProtoId<ReagentPrototype>[] WaterReagents = ["Water", "Holywater"];

    /// <summary>
    /// Minimal share of water in a liquid for it to count as water.
    /// </summary>
    public const float WaterShareThreshold = 0.5f;

    /// <summary>
    /// Wetness gained per unit of water in the stepped-in liquid.
    /// </summary>
    public const float WetnessPerUnit = 0.05f;

    /// <summary>
    /// Contamination gained per unit of a dirty liquid.
    /// </summary>
    public const float ContaminationPerUnit = 0.01f;

    /// <summary>
    /// Maximum contamination a single dirty liquid contact adds to the body.
    /// </summary>
    public const float MaxContactContamination = 0.18f;

    /// <summary>
    /// Contamination added each second while standing or lying in a dirty liquid.
    /// </summary>
    public const float EnvironmentContaminationPerSecond = 0.02f;

    /// <summary>
    /// Minimum time between two contacts for one entity.
    /// </summary>
    public static readonly TimeSpan ContactCooldown = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Wetness gained per second by standing on a water tile.
    /// </summary>
    public const float WaterTileSoakPerSecond = 0.2f;

    private static readonly TimeSpan SoakInterval = TimeSpan.FromSeconds(1);

    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedWetnessSystem _wetness = default!;
    [Dependency] private SharedContaminationSystem _contamination = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    private readonly HashSet<Entity<SolutionComponent>> _nearbySolutions = new();
    private readonly HashSet<Entity<PuddleComponent>> _nearbyPuddles = new();
    private readonly HashSet<Entity<WetnessComponent>> _nearbyBodies = new();
    private readonly HashSet<Entity<ItemComponent>> _nearbyItems = new();
    private TimeSpan _nextSoak;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PuddleComponent, StepTriggeredOnEvent>(OnPuddleStepped);
        SubscribeLocalEvent<PuddleComponent, EndCollideEvent>(OnPuddleLeft);
        SubscribeLocalEvent<PuddleComponent, StartCollideEvent>(OnPuddleEntered);
        SubscribeLocalEvent<StepTriggerComponent, StepTriggeredOnEvent>(OnLiquidTileStepped);
        SubscribeLocalEvent<StandingStateComponent, DownedEvent>(OnDowned);
    }

    /// <summary>
    /// Falling over in a puddle dirties the whole body, even if the character never stepped on it.
    /// </summary>
    private void OnDowned(Entity<StandingStateComponent> ent, ref DownedEvent args)
    {
        var xform = Transform(ent.Owner);
        if (!IsLookupSafe(ent.Owner, xform))
            return;

        _nearbyPuddles.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, 0.4f, _nearbyPuddles);

        foreach (var puddle in _nearbyPuddles)
            TryApplyPuddleContact(puddle, ent.Owner, fullBody: true);
    }

    /// <summary>
    /// Standing on a water tile keeps soaking the character. The same pass lets small amounts of a
    /// dirty liquid soak into clothes, bare skin and items, so merely walking past is a light stain
    /// while staying in it has a real effect.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextSoak)
            return;

        _nextSoak = _timing.CurTime + SoakInterval;

        SoakLiquidTiles();
        SoakDirtyPuddles();
    }

    private void SoakLiquidTiles()
    {
        var query = EntityQueryEnumerator<WetnessComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (TryComp<PuddleComponent>(uid, out _) || !IsLookupSafe(uid, xform))
                continue;

            _nearbySolutions.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, 0.4f, _nearbySolutions);

            foreach (var nearby in _nearbySolutions)
            {
                if (HasComp<PuddleComponent>(nearby.Owner) || !HasComp<StepTriggerComponent>(nearby.Owner))
                    continue;

                if (!_solutions.TryGetSolution(nearby.Owner, nearby.Comp.Id, out _, out var solution)
                    || solution == null)
                    continue;

                if (IsWater(solution))
                {
                    _wetness.TryAddWetness((uid, (WetnessComponent?) null), WaterTileSoakPerSecond);
                }
                else
                {
                    ApplyEnvironmentContact(uid, solution);
                }

                break;
            }
        }
    }

    private void SoakDirtyPuddles()
    {
        var query = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (query.MoveNext(out var puddleUid, out var puddle, out var xform))
        {
            if (!IsLookupSafe(puddleUid, xform))
                continue;

            if (!_solutions.ResolveSolution(puddleUid, puddle.SolutionName, ref puddle.Solution, out var solution))
                continue;

            if (solution == null || solution.Volume <= 0 || IsWater(solution))
                continue;

            var color = solution.GetColor(ProtoMan);
            if (color.A <= 0f)
                continue;

            var reagent = GetDominantReagent(solution);
            var dna = SharedContaminationSystem.GetSolutionDna(solution);

            _nearbyBodies.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, 0.4f, _nearbyBodies);

            foreach (var body in _nearbyBodies)
            {
                if (body.Owner == puddleUid || !TryComp<ContaminationComponent>(body.Owner, out var contamination))
                    continue;

                var amount = GetEnvironmentAmount(solution);
                if (amount <= 0f)
                    continue;

                var downed = TryComp<StandingStateComponent>(body.Owner, out var standing) && !standing.Standing;
                ApplyContaminationContact(body.Owner, contamination, amount, color, reagent, dna, fullBody: downed);
            }

            _nearbyItems.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, 0.4f, _nearbyItems);

            foreach (var item in _nearbyItems)
            {
                if (TerminatingOrDeleted(item.Owner))
                    continue;

                // Items inside a bag or pocket are shielded by the container. A dirty bag must not
                // magically transfer its grime to everything stored inside it.
                if (_container.TryGetContainingContainer(item.Owner, out _) || !_contamination.CanBeContaminated(item.Owner))
                    continue;

                var contamination = EnsureComp<ContaminationComponent>(item.Owner);
                var amount = GetEnvironmentAmount(solution);
                if (amount <= 0f)
                    continue;

                _contamination.TryExposeContamination(
                    (item.Owner, contamination), amount, color, reagent, dna, ContaminationPattern.Soak);
            }
        }
    }

    private void ApplyEnvironmentContact(EntityUid uid, Solution solution)
    {
        if (solution.Volume <= 0f || !TryComp<ContaminationComponent>(uid, out var contamination))
            return;

        var color = solution.GetColor(ProtoMan);
        if (color.A <= 0f)
            return;

        var amount = GetEnvironmentAmount(solution);
        if (amount <= 0f)
            return;

        var reagent = GetDominantReagent(solution);
        var dna = SharedContaminationSystem.GetSolutionDna(solution);
        var downed = TryComp<StandingStateComponent>(uid, out var standing) && !standing.Standing;
        ApplyContaminationContact(uid, contamination, amount, color, reagent, dna, fullBody: downed);
    }

    /// <summary>
    /// A small per-second amount, capped for large puddles. A shallow smear stains slowly; a deep
    /// pool does not become disproportionately fast.
    /// </summary>
    private static float GetEnvironmentAmount(Solution solution)
    {
        var total = solution.Volume.Float();
        return MathF.Min(EnvironmentContaminationPerSecond, 0.004f + total * 0.0005f);
    }

    private void ApplyContaminationContact(
        EntityUid tripper,
        ContaminationComponent contamination,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? stainReagent,
        IReadOnlyCollection<string>? dna,
        bool fullBody)
    {
        if (fullBody)
        {
            _contamination.TryExposeContamination(
                (tripper, contamination), amount, color, stainReagent, dna, ContaminationPattern.Soak);
            _contamination.TryStainEquipment(
                tripper, amount, color, stainReagent, dna,
                slots: SharedContaminationSystem.ImmersionSlots,
                pattern: ContaminationPattern.Soak);
            _contamination.TryAddHandContamination(tripper, amount * 0.6f, color, stainReagent, dna);

            if (!_inventory.TryGetSlotEntity(tripper, "shoes", out _))
                AddFeetContamination(contamination, amount, color);

            return;
        }

        // Walking through only dirties the feet: the shoes if there are any, otherwise the bare
        // feet on the body. Taking dirty shoes off must leave clean bare footprints.
        if (_inventory.TryGetSlotEntity(tripper, "shoes", out _))
        {
            _contamination.TryStainEquipment(
                tripper, amount, color, stainReagent, dna,
                slots: ["shoes"],
                pattern: ContaminationPattern.Soak);
            return;
        }

        _contamination.TryExposeContamination(
            (tripper, contamination), amount * 0.25f, color, stainReagent, dna, ContaminationPattern.Soak);

        // Bare feet carry the stain on the soles; that is what barefoot tracks come from.
        AddFeetContamination(contamination, amount, color);
    }

    /// <summary>
    /// Entity lookups walk the physics broadphase of the grid, which is gone once the grid or map is
    /// being torn down. Falling over while a round restarts must not throw during that window.
    /// </summary>
    private bool IsLookupSafe(EntityUid uid, TransformComponent xform)
    {
        if (TerminatingOrDeleted(uid))
            return false;

        if (xform.GridUid is { } grid && TerminatingOrDeleted(grid))
            return false;

        if (xform.MapUid is { } map && TerminatingOrDeleted(map))
            return false;

        return true;
    }

    private void OnPuddleStepped(Entity<PuddleComponent> puddle, ref StepTriggeredOnEvent args)
    {
        TryApplyPuddleContact(puddle, args.Tripper, fullBody: false);
    }

    /// <summary>
    /// Entering the puddle counts even without a step: falling or being thrown into it still
    /// dirties the whole body.
    /// </summary>
    private void OnPuddleEntered(Entity<PuddleComponent> puddle, ref StartCollideEvent args)
    {
        // Entering the puddle is just walking into it: only the feet get dirty. Falling over in it
        // is handled by the downed event and does dirty the whole body.
        TryApplyPuddleContact(puddle, args.OtherEntity, fullBody: false);
    }

    /// <summary>
    /// Moving through a puddle without triggering its step trigger still counts.
    /// </summary>
    private void OnPuddleLeft(Entity<PuddleComponent> puddle, ref EndCollideEvent args)
    {
        TryApplyPuddleContact(puddle, args.OtherEntity, fullBody: false);
    }

    /// <summary>
    /// Any other entity that is a steppable liquid, for example the water floor tile.
    /// </summary>
    private void OnLiquidTileStepped(Entity<StepTriggerComponent> tile, ref StepTriggeredOnEvent args)
    {
        if (TerminatingOrDeleted(tile.Owner) || TerminatingOrDeleted(args.Tripper))
            return;

        if (HasComp<PuddleComponent>(tile.Owner))
            return;

        if (!TryComp<SolutionComponent>(tile.Owner, out var solutionComp))
            return;

        if (!_solutions.TryGetSolution(tile.Owner, solutionComp.Id, out _, out var solution) || solution == null)
            return;

        ApplyContact(args.Tripper, solution, fullBody: false);
    }

    private void TryApplyPuddleContact(Entity<PuddleComponent> puddle, EntityUid tripper, bool fullBody)
    {
        if (TerminatingOrDeleted(puddle.Owner) || TerminatingOrDeleted(tripper))
            return;

        if (!_solutions.ResolveSolution(puddle.Owner, puddle.Comp.SolutionName, ref puddle.Comp.Solution, out var solution))
            return;

        ApplyContact(tripper, solution, fullBody);
    }

    private void ApplyContact(EntityUid tripper, Solution solution, bool fullBody)
    {
        if (TerminatingOrDeleted(tripper))
            return;

        if (!TryComp<WetnessComponent>(tripper, out var wetness))
            return;

        // Crawling through a puddle soaks the whole body, not just the soles.
        if (TryComp<StandingStateComponent>(tripper, out var standing) && !standing.Standing)
            fullBody = true;

        var now = _timing.CurTime;
        if (now < wetness.NextPuddleContact)
            return;

        var total = solution.Volume.Float();
        if (total <= 0f)
            return;

        wetness.NextPuddleContact = now + ContactCooldown;

        if (IsWater(solution))
        {
            var water = solution.GetTotalPrototypeQuantity(WaterReagents).Float();
            _wetness.TryAddWetness(
                (tripper, wetness),
                MathF.Min(water * WetnessPerUnit, wetness.MaxPickupPerContact));
            return;
        }

        if (!TryComp<ContaminationComponent>(tripper, out var contamination))
            return;

        var color = solution.GetColor(ProtoMan);
        if (color.A <= 0f)
            return;

        var amount = MathF.Min(total * ContaminationPerUnit, MaxContactContamination);

        // Remember what the liquid looks like, so tracks and evidence carry the right reagent
        // instead of defaulting to blood.
        var stainReagent = GetDominantReagent(solution);
        var dna = SharedContaminationSystem.GetSolutionDna(solution);

        ApplyContaminationContact(tripper, contamination, amount, color, stainReagent, dna, fullBody);
    }

    private ProtoId<ReagentPrototype>? GetDominantReagent(Solution solution)
    {
        if (solution.Contents.Count == 0)
            return null;

        return solution.Contents
            .OrderByDescending(reagent => reagent.Quantity)
            .First()
            .Reagent
            .Prototype;
    }

    private void AddFeetContamination(ContaminationComponent contamination, float amount, Color color)
    {
        var remaining = Math.Clamp(1f - contamination.FeetLevel, 0f, 1f);
        var effective = amount * MathF.Pow(remaining, ContaminationRules.DiminishingExponent);
        if (effective <= 0f)
            return;

        var total = contamination.FeetLevel + effective;

        contamination.FeetColor = contamination.FeetLevel <= 0f
            ? color
            : Color.InterpolateBetween(contamination.FeetColor, color, effective / total);

        contamination.FeetLevel = Math.Clamp(total, 0f, ContaminationComponent.MaxLevel);

        var owner = contamination.Owner;
        Dirty(owner, contamination);
    }

    private static bool IsWater(Solution solution)
    {
        var total = solution.Volume.Float();
        if (total <= 0f)
            return false;

        var water = solution.GetTotalPrototypeQuantity(WaterReagents).Float();
        return water > 0f && water / total >= WaterShareThreshold;
    }
}
