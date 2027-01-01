// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Client._VanGuard.Vision.Overlays;
using Content.Shared._VanGuard.NullSpace.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory.Events;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.NullSpace;

/// <summary>
/// Local-player registration for the NullSpace screen shader. Remote viewers are
/// intentionally not supported until the Stage 3 remote-viewer stack is available.
/// </summary>
public sealed partial class NullSpaceSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    private static readonly ProtoId<ShaderPrototype> NullSpaceShader = "NullSpaceShader";

    private NullSpaceOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShowNullSpaceComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<ShowNullSpaceComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ShowNullSpaceComponent, LocalPlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<ShowNullSpaceComponent, LocalPlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<ShowNullSpaceComponent, GotEquippedEvent>(OnEquipped);

        _overlay = new(_prototypeManager.Index(NullSpaceShader));
    }

    private void OnInit(Entity<ShowNullSpaceComponent> ent, ref ComponentInit args)
    {
        if (ent.Owner != _player.LocalEntity)
            return;

        if (ent.Comp.ShowShader)
            Add();
    }

    private void OnShutdown(Entity<ShowNullSpaceComponent> ent, ref ComponentShutdown args)
        => Update();

    private void OnPlayerAttached(Entity<ShowNullSpaceComponent> ent, ref LocalPlayerAttachedEvent args)
    {
        if (ent.Comp.ShowShader)
            Add();
    }

    private void OnPlayerDetached(Entity<ShowNullSpaceComponent> ent, ref LocalPlayerDetachedEvent args)
        => Remove();

    private void OnEquipped(Entity<ShowNullSpaceComponent> ent, ref GotEquippedEvent args)
    {
        if (args.EquipTarget != _player.LocalEntity
            || !ent.Comp.ShowShader
            || !TryComp<ClothingComponent>(ent, out var clothing)
            || !clothing.Slots.HasFlag(args.SlotFlags))
            return;

        Add();
    }

    private void Update()
    {
        if (_player.LocalEntity is { } local
            && TryComp<ShowNullSpaceComponent>(local, out var show)
            && show.ShowShader)
            Add();
        else
            Remove();
    }

    private void Add() => _overlayMan.AddOverlay(_overlay);

    private void Remove() => _overlayMan.RemoveOverlay(_overlay);
}
