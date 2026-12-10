using Content.Shared._VanGuard.Wetness;
using Content.Shared.EntityEffects;

namespace Content.Shared._VanGuard.EntityEffects;

/// <summary>
/// Wets the target entity. The effect scale is the amount of reagent that touched it, so a splash
/// wets less than a bucket and a bucket wets less than a shower.
/// </summary>
public sealed partial class AddWetnessEntityEffectSystem : EntityEffectSystem<WetnessComponent, AddWetness>
{
    [Dependency] private SharedWetnessSystem _wetness = default!;

    protected override void Effect(Entity<WetnessComponent> entity, ref EntityEffectEvent<AddWetness> args)
    {
        var units = args.Effect.Amount * args.Scale;
        if (units <= 0f)
            return;

        _wetness.TryAddWetness((entity.Owner, entity.Comp), units * entity.Comp.WetnessPerUnit);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class AddWetness : EntityEffectBase<AddWetness>
{
    /// <summary>
    /// Multiplier applied to the amount of reagent that touched the entity.
    /// </summary>
    [DataField]
    public float Amount = 1f;
}
