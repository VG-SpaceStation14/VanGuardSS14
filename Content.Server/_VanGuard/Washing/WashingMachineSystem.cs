using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VanGuard.Washing;

/// <summary>
/// Runs the laundry cycle of a <see cref="WashingMachineComponent"/>: open the door, load clothes,
/// close it, start the drum, and take the clean laundry out afterwards.
/// </summary>
public sealed partial class WashingMachineSystem : EntitySystem
{
    private static readonly SpriteSpecifier IconOpen =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/open.svg.192dpi.png"));

    private static readonly SpriteSpecifier IconClose =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/close.svg.192dpi.png"));

    private static readonly SpriteSpecifier IconTake =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png"));

    private static readonly SpriteSpecifier IconWash =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/bubbles.svg.192dpi.png"));

    /// <summary>
    /// Clothing slots that count as laundry. A crowbar is wearable on the belt, so the clothing
    /// component alone is not enough to tell laundry from tools.
    /// </summary>
    private const SlotFlags LaundrySlots =
        SlotFlags.HEAD | SlotFlags.MASK | SlotFlags.OUTERCLOTHING |
        SlotFlags.INNERCLOTHING | SlotFlags.GLOVES | SlotFlags.FEET;

    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedWashingSystem _washing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WashingMachineComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<WashingMachineComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WashingMachineComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WashingMachineComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAlternativeVerbs);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WashingMachineComponent>();

        while (query.MoveNext(out var uid, out var machine))
        {
            if (!machine.Busy || now < machine.NextUpdate)
                continue;

            machine.NextUpdate = now + TimeSpan.FromSeconds(1);

            var container = _container.EnsureContainer<Container>(uid, machine.ContainerId);
            foreach (var item in container.ContainedEntities)
                _washing.Wash(item, 0f, machine.WashPerSecond, washEquipment: false);

            if (now < machine.CycleEnd)
                continue;

            Finish(uid, machine);
        }
    }

    private void OnInteractHand(Entity<WashingMachineComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (ent.Comp.Busy)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-busy"), ent.Owner, args.User);
            return;
        }

        ToggleDoor(ent, args.User);
    }

    private void OnInteractUsing(Entity<WashingMachineComponent> ent, ref InteractUsingEvent args)
    {
        // Only laundry goes in. Tools and other solid objects would wreck the drum, and tools also
        // need to reach the machine for construction and deconstruction.
        if (args.Handled
            || !TryComp<ClothingComponent>(args.Used, out var clothing)
            || (clothing.Slots & LaundrySlots) == 0)
            return;

        args.Handled = true;

        if (ent.Comp.Busy)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-busy"), ent.Owner, args.User);
            return;
        }

        if (!ent.Comp.Open)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-door-closed"), ent.Owner, args.User);
            return;
        }

        var container = _container.EnsureContainer<Container>(ent.Owner, ent.Comp.ContainerId);
        if (container.Count >= ent.Comp.Capacity)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-full"), ent.Owner, args.User);
            return;
        }

        // The item may still be in the user's hand.
        if (_container.TryGetContainingContainer(args.Used, out var oldContainer))
            _container.Remove(args.Used, oldContainer);

        if (!_container.Insert(args.Used, container))
            return;

        _popup.PopupEntity(Loc.GetString("washing-machine-inserted", ("item", args.Used)), ent.Owner, args.User);
        RefreshState(ent);
    }

    private void OnGetVerbs(Entity<WashingMachineComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var user = args.User;

        if (!ent.Comp.Busy)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Act = () => ToggleDoor(ent, user),
                Icon = ent.Comp.Open ? IconClose : IconOpen,
                Text = Loc.GetString(ent.Comp.Open ? "washing-machine-verb-close" : "washing-machine-verb-open"),
                Message = Loc.GetString(ent.Comp.Open
                    ? "washing-machine-verb-close-message"
                    : "washing-machine-verb-open-message"),
                DoContactInteraction = false,
            });
        }

        if (ent.Comp.HasItems && !ent.Comp.Busy)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Act = () => TryStartWash(ent, user),
                Icon = IconWash,
                Text = Loc.GetString("washing-machine-verb-start"),
                Message = Loc.GetString("washing-machine-verb-start-message"),
                DoContactInteraction = false,
            });
        }

        if (ent.Comp.HasItems && ent.Comp.Open && !ent.Comp.Busy)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Act = () => TakeOut(ent, user),
                Icon = IconTake,
                Text = Loc.GetString("washing-machine-verb-take"),
                Message = Loc.GetString("washing-machine-verb-take-message"),
                DoContactInteraction = false,
            });
        }
    }

    /// <summary>
    /// Alt-click takes the laundry out of an open machine, or starts the wash on a closed one.
    /// </summary>
    private void OnGetAlternativeVerbs(Entity<WashingMachineComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || ent.Comp.Busy)
            return;

        var user = args.User;

        if (ent.Comp.Open && ent.Comp.HasItems)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Act = () => TakeOut(ent, user),
                Icon = IconTake,
                Text = Loc.GetString("washing-machine-verb-take"),
                Message = Loc.GetString("washing-machine-verb-take-message"),
                DoContactInteraction = false,
            });
        }

        if (!ent.Comp.Open && ent.Comp.HasItems)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Act = () => TryStartWash(ent, user),
                Icon = IconWash,
                Text = Loc.GetString("washing-machine-verb-start"),
                Message = Loc.GetString("washing-machine-verb-start-message"),
                DoContactInteraction = false,
            });
        }
    }

    private void ToggleDoor(Entity<WashingMachineComponent> ent, EntityUid user)
    {
        ent.Comp.Open = !ent.Comp.Open;
        _audio.PlayPvs(ent.Comp.DoorSound, ent.Owner);
        _popup.PopupEntity(
            Loc.GetString(ent.Comp.Open ? "washing-machine-opened" : "washing-machine-closed"),
            ent.Owner,
            user);
        Dirty(ent.Owner, ent.Comp);
    }

    /// <summary>
    /// Starts a cycle if the machine is closed and has laundry in it.
    /// </summary>
    public bool TryStartWash(Entity<WashingMachineComponent> ent, EntityUid user)
    {
        if (ent.Comp.Busy || !ent.Comp.HasItems)
            return false;

        if (ent.Comp.Open)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-close-door"), ent.Owner, user);
            return false;
        }

        ent.Comp.Busy = true;
        ent.Comp.CycleEnd = _timing.CurTime + ent.Comp.CycleTime;
        ent.Comp.NextUpdate = _timing.CurTime;

        _audio.PlayPvs(ent.Comp.WashSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("washing-machine-started"), ent.Owner, user);
        Dirty(ent.Owner, ent.Comp);
        return true;
    }

    private void TakeOut(Entity<WashingMachineComponent> ent, EntityUid user)
    {
        if (!ent.Comp.Open)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-open-door"), ent.Owner, user);
            return;
        }

        var container = _container.EnsureContainer<Container>(ent.Owner, ent.Comp.ContainerId);
        var coordinates = Transform(ent.Owner).Coordinates;

        foreach (var item in new List<EntityUid>(container.ContainedEntities))
        {
            _container.Remove(item, container);
            _transforms.SetCoordinates(item, coordinates);
        }

        _popup.PopupEntity(Loc.GetString("washing-machine-taken"), ent.Owner, user);
        RefreshState(ent);
    }

    private void Finish(EntityUid uid, WashingMachineComponent machine)
    {
        machine.Busy = false;
        machine.NextUpdate = TimeSpan.Zero;

        var container = _container.EnsureContainer<Container>(uid, machine.ContainerId);
        foreach (var item in container.ContainedEntities)
            _washing.Wash(item, 0f, 1f, washEquipment: false);

        _audio.PlayPvs(machine.DoorSound, uid);
        RefreshState((uid, machine));
    }

    private void RefreshState(Entity<WashingMachineComponent> ent)
    {
        var container = _container.EnsureContainer<Container>(ent.Owner, ent.Comp.ContainerId);

        var bloody = false;
        foreach (var item in container.ContainedEntities)
        {
            if (TryComp<ContaminationComponent>(item, out var contamination)
                && contamination.Level >= ent.Comp.BloodyThreshold)
            {
                bloody = true;
                break;
            }
        }

        ent.Comp.HasItems = container.Count > 0;
        ent.Comp.Bloody = bloody;
        Dirty(ent.Owner, ent.Comp);
    }
}
