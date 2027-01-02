// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Actions;
using Content.Shared.Inventory.Events;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Vision;

public sealed partial class ThermalVisionGearSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    private static readonly EntProtoId ThermalAction = "ActionToggleThermal";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ThermalVisionGearComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<ThermalVisionGearComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<ThermalVisionGearComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnEquipped(Entity<ThermalVisionGearComponent> ent, ref GotEquippedEvent args)
    {
        if (ent.Comp.SlotFlags != args.SlotFlags)
            return;

        // An innate thermal-vision species already has the component and action.
        if (TryComp<ThermalVisionComponent>(args.EquipTarget, out _))
            return;

        var vision = EnsureComp<ThermalVisionComponent>(args.EquipTarget);
        vision.FromGear = true;
        vision.SourceItem = ent.Owner;
        vision.Active = ent.Comp.StartActive;
        vision.SoundOn = ent.Comp.SoundOn;
        vision.SoundOff = ent.Comp.SoundOff;
        _actions.AddAction(args.EquipTarget, ref vision.ActionEntity, ThermalAction);
        ent.Comp.User = args.EquipTarget;
        Dirty(args.EquipTarget, vision);
    }

    private void OnUnequipped(Entity<ThermalVisionGearComponent> ent, ref GotUnequippedEvent args)
        => RemoveFromUser(ent, args.EquipTarget);

    private void OnShutdown(Entity<ThermalVisionGearComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.User is { } user)
            RemoveFromUser(ent, user);
    }

    private void RemoveFromUser(Entity<ThermalVisionGearComponent> item, EntityUid user)
    {
        if (TryComp<ThermalVisionComponent>(user, out var vision)
            && vision.FromGear
            && vision.SourceItem == item.Owner)
        {
            RemCompDeferred<ThermalVisionComponent>(user);
        }

        if (item.Comp.User == user)
            item.Comp.User = null;
    }
}
