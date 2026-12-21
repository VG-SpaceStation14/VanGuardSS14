using Content.Shared._VanGuard.Contamination;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.EntityEffects;

/// <summary>
/// Washes contamination off the target entity.
/// </summary>
/// <remarks>
/// The effect deliberately does not name a cleaning reagent. The reagent that actually touched the
/// entity is known where the reaction is handled, and that is where it is put into the contamination
/// solution so the standard chemistry pipeline can run over it. This effect only has to take the
/// dirt away, which it can do without inventing a reagent that may not be present.
/// </remarks>
public sealed partial class WashContaminationEntityEffectSystem : EntityEffectSystem<ContaminationComponent, WashContamination>
{
    [Dependency] private SharedContaminationSystem _contamination = default!;

    protected override void Effect(Entity<ContaminationComponent> entity, ref EntityEffectEvent<WashContamination> args)
    {
        var units = args.Effect.Amount * args.Scale;
        if (units <= 0f)
            return;

        // No reagent is introduced here, so this wash can never conjure one and can never set off a
        // reaction that the reaction prototypes did not authorise.
        _contamination.TryWash((entity.Owner, entity.Comp), units * entity.Comp.WashPerUnit);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class WashContamination : EntityEffectBase<WashContamination>
{
    /// <summary>
    /// Multiplier applied to the amount of reagent that touched the entity.
    /// </summary>
    [DataField]
    public float Amount = 1f;
}
