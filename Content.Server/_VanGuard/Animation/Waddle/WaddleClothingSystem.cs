using Content.Shared._VanGuard.Animation.Waddle;
using Content.Shared.Clothing;

namespace Content.Server._VanGuard.Animation.Waddle;

/// <summary>
/// Applies <see cref="WaddleAnimationComponent"/> to whoever wears an item with
/// <see cref="WaddleClothingComponent"/> and removes it once the last source is gone.
/// </summary>
public sealed partial class WaddleClothingSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WaddleClothingComponent, ClothingGotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WaddleClothingComponent, ClothingGotUnequippedEvent>(OnUnequipped);
    }

    private void OnEquipped(Entity<WaddleClothingComponent> ent, ref ClothingGotEquippedEvent args)
    {
        if (args.Wearer == ent.Owner)
            return;

        var waddle = EnsureComp<WaddleAnimationComponent>(args.Wearer);
        waddle.ClothingSources++;

        if (ent.Comp.StepDuration is { } stepDuration)
            waddle.StepDuration = stepDuration;

        if (ent.Comp.Tilt is { } tilt)
            waddle.Tilt = tilt;

        if (ent.Comp.Hop is { } hop)
            waddle.Hop = hop;

        Dirty(args.Wearer, waddle);
    }

    private void OnUnequipped(Entity<WaddleClothingComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        if (!TryComp<WaddleAnimationComponent>(args.Wearer, out var waddle))
            return;

        waddle.ClothingSources = Math.Max(0, waddle.ClothingSources - 1);
        if (waddle.ClothingSources == 0)
        {
            RemCompDeferred<WaddleAnimationComponent>(args.Wearer);
            return;
        }

        Dirty(args.Wearer, waddle);
    }
}
