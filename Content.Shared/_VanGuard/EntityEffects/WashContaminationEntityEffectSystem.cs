using Content.Shared._VanGuard.Contamination;
using Content.Shared.EntityEffects;

namespace Content.Shared._VanGuard.EntityEffects;

/// <summary>
/// Washes contamination off the target entity. The effect scale is the amount of cleaning reagent
/// that touched it, so a splash rinses off less than a thorough wash.
/// </summary>
public sealed partial class WashContaminationEntityEffectSystem : EntityEffectSystem<ContaminationComponent, WashContamination>
{
    [Dependency] private SharedContaminationSystem _contamination = default!;

    protected override void Effect(Entity<ContaminationComponent> entity, ref EntityEffectEvent<WashContamination> args)
    {
        var units = args.Effect.Amount * args.Scale;
        if (units <= 0f)
            return;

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
