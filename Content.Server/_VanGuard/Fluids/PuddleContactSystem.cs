using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Fluids;

/// <summary>
/// Turns stepping into a puddle into the matching body state: water wets, everything else stains.
/// </summary>
/// <remarks>
/// This is the single handler for puddle step triggers so that wetness and contamination keep
/// separate states while sharing one world interaction. The rule is deliberately simple: a puddle
/// that is mostly water wets, any other puddle stains with its reagent colour.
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

    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedWetnessSystem _wetness = default!;
    [Dependency] private SharedContaminationSystem _contamination = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PuddleComponent, StepTriggeredOnEvent>(OnPuddleStepped);
    }

    private void OnPuddleStepped(Entity<PuddleComponent> puddle, ref StepTriggeredOnEvent args)
    {
        if (!_solutions.ResolveSolution(puddle.Owner, puddle.Comp.SolutionName, ref puddle.Comp.Solution, out var solution))
            return;

        var total = solution.Volume.Float();
        if (total <= 0f)
            return;

        if (TryComp<WetnessComponent>(args.Tripper, out var wetness))
        {
            var water = solution.GetTotalPrototypeQuantity(WaterReagents).Float();
            if (water > 0f && water / total >= WaterShareThreshold)
            {
                _wetness.TryAddWetness(
                    (args.Tripper, wetness),
                    MathF.Min(water * WetnessPerUnit, wetness.MaxPickupPerContact));
                return;
            }
        }

        if (!TryComp<ContaminationComponent>(args.Tripper, out var contamination))
            return;

        var color = solution.GetColor(ProtoMan);
        if (color.A <= 0f)
            return;

        var amount = MathF.Min(total * ContaminationPerUnit, contamination.MaxPickupPerContact);

        _contamination.TryAddContamination(
            (args.Tripper, contamination),
            amount,
            color);

        // Shoes are what actually walked into the puddle, so they catch most of it.
        _contamination.TryStainEquipment(
            args.Tripper,
            amount,
            color,
            slots: ["shoes"]);
    }
}
