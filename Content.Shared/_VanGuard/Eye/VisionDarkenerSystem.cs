// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Clothing;
using Content.Shared.Inventory;

namespace Content.Shared._VanGuard.Eye;

public sealed partial class VisionDarkenerSystem : EntitySystem
{
    [Dependency] private SharedDarkenedVisionSystem _darkenedVision = default!;
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VisionDarkenerComponent, GetVisionDarkeningEvent>(OnGetVisionDarkening);
        SubscribeLocalEvent<VisionDarkenerComponent, InventoryRelayedEvent<GetVisionDarkeningEvent>>(OnGetVisionDarkening);

        SubscribeLocalEvent<VisionDarkenerComponent, ClothingGotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<VisionDarkenerComponent, ClothingGotUnequippedEvent>(OnGotUnquipped);
    }

    private void OnGetVisionDarkening(Entity<VisionDarkenerComponent> ent, ref GetVisionDarkeningEvent args)
    {
        args.Strength += ent.Comp.Strength;
    }

    private void OnGetVisionDarkening(Entity<VisionDarkenerComponent> ent, ref InventoryRelayedEvent<GetVisionDarkeningEvent> args)
    {
        args.Args.Strength += ent.Comp.Strength;
    }

    private void OnGotEquipped(Entity<VisionDarkenerComponent> ent, ref ClothingGotEquippedEvent args)
    {
        _darkenedVision.UpdateVisionDarkening(args.Wearer);
    }

    private void OnGotUnquipped(Entity<VisionDarkenerComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        _darkenedVision.UpdateVisionDarkening(args.Wearer);
    }
}
