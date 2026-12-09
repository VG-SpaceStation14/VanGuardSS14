using Content.Shared._VanGuard.Contamination;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reaction;

namespace Content.Server._VanGuard.Contamination;

/// <summary>
/// Applies grime when something other than water splashes onto a contaminated-capable entity.
/// </summary>
/// <remarks>
/// The handler is anchored on <see cref="ContaminationComponent"/> rather than on
/// <see cref="ReactiveComponent"/>: the reactive event already has an owner in the shared effects
/// system, and an entity may only have a single subscription per component and event.
/// </remarks>
public sealed partial class ContaminationSystem : SharedContaminationSystem
{
    /// <summary>
    /// Reagents that clean instead of staining. Everything else leaves a stain.
    /// </summary>
    private static readonly HashSet<string> CleanReagents =
    [
        "Water",
        "Holywater",
        "Bleach",
        "SpaceCleaner",
        "SoapReagent",
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ReactionEntityEvent>(OnReaction);
    }

    private void OnReaction(Entity<ContaminationComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch || CleanReagents.Contains(args.Reagent.ID))
            return;

        var color = args.Reagent.SubstanceColor;
        if (color.A <= 0f)
            return;

        var amount = MathF.Min(
            args.ReagentQuantity.Quantity.Float() * ent.Comp.ContaminationPerUnit,
            ent.Comp.MaxPickupPerContact);

        TryAddContamination((ent.Owner, ent.Comp), amount, color);
    }
}
