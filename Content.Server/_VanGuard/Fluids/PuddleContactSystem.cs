using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Fluids;

/// <summary>
/// Turns contact with a puddle into the matching body state: water wets, everything else stains.
/// </summary>
/// <remarks>
/// Contact is taken from two places so it works whether the mob steps on the puddle or simply moves
/// through it: the puddle step trigger and the end of the physical overlap. Both paths share one
/// short cooldown, so walking through a puddle cannot apply the same stain twice in one step.
///
/// The rule is deliberately simple: a puddle that is mostly water wets, any other puddle stains the
/// body with its reagent colour and stains the shoes that walked into it.
/// </remarks>
public sealed partial class PuddleContactSystem : EntitySystem
{
    /// <summary>
    /// Reagents that count as water for the wet/stain decision.
    /// </summary>
    public static readonly ProtoId<ReagentPrototype>[] WaterReagents = ["Water", "Holywater"];

    /// <summary>
    /// Minimal share of water in a puddle for it to count as water.
    /// </summary>
    public const float WaterShareThreshold = 0.5f;

    /// <summary>
    /// Wetness gained per unit of water in the stepped-in puddle.
    /// </summary>
    public const float WetnessPerUnit = 0.05f;

    /// <summary>
    /// Contamination gained per unit of a dirty puddle.
    /// </summary>
    public const float ContaminationPerUnit = 0.03f;

    /// <summary>
    /// Minimum time between two puddle contacts for one entity.
    /// </summary>
    public static readonly TimeSpan ContactCooldown = TimeSpan.FromSeconds(0.5);

    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedWetnessSystem _wetness = default!;
    [Dependency] private SharedContaminationSystem _contamination = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PuddleComponent, StepTriggeredOnEvent>(OnPuddleStepped);
        SubscribeLocalEvent<PuddleComponent, EndCollideEvent>(OnPuddleLeft);
    }

    private void OnPuddleStepped(Entity<PuddleComponent> puddle, ref StepTriggeredOnEvent args)
    {
        TryApplyContact(puddle, args.Tripper);
    }

    /// <summary>
    /// Walking through a puddle without triggering its step trigger still counts as contact.
    /// </summary>
    private void OnPuddleLeft(Entity<PuddleComponent> puddle, ref EndCollideEvent args)
    {
        TryApplyContact(puddle, args.OtherEntity);
    }

    private void TryApplyContact(Entity<PuddleComponent> puddle, EntityUid tripper)
    {
        if (!TryComp<WetnessComponent>(tripper, out var wetness))
            return;

        var now = _timing.CurTime;
        if (now < wetness.NextPuddleContact)
            return;

        if (!_solutions.ResolveSolution(puddle.Owner, puddle.Comp.SolutionName, ref puddle.Comp.Solution, out var solution))
            return;

        var total = solution.Volume.Float();
        if (total <= 0f)
            return;

        wetness.NextPuddleContact = now + ContactCooldown;

        var water = solution.GetTotalPrototypeQuantity(WaterReagents).Float();
        if (water > 0f && water / total >= WaterShareThreshold)
        {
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

        var amount = MathF.Min(total * ContaminationPerUnit, contamination.MaxPickupPerContact);

        _contamination.TryAddContamination(
            (tripper, contamination),
            amount,
            color);

        // Shoes are what actually walked into the puddle, so they catch most of it.
        _contamination.TryStainEquipment(
            tripper,
            amount,
            color,
            slots: ["shoes"]);
    }
}
