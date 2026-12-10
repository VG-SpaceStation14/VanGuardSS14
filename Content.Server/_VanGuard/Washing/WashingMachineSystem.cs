using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Washing;

/// <summary>
/// Runs the laundry cycle of a <see cref="WashingMachineComponent"/>: insert clothes, start the drum,
/// and the load is rinsed through <see cref="SharedWashingSystem"/> while it spins.
/// </summary>
public sealed partial class WashingMachineSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedWashingSystem _washing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WashingMachineComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WashingMachineComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<WashingMachineComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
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

    private void OnInteractUsing(Entity<WashingMachineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!HasComp<ItemComponent>(args.Used))
            return;

        args.Handled = true;

        if (ent.Comp.Busy)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-busy"), ent.Owner, args.User);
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

        if (!ent.Comp.HasItems)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-empty"), ent.Owner, args.User);
            return;
        }

        TryStartWash(ent, args.User);
    }

    private void OnGetVerbs(Entity<WashingMachineComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var user = args.User;

        if (ent.Comp.HasItems && !ent.Comp.Busy)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Act = () => TryStartWash(ent, user),
                Text = Loc.GetString("washing-machine-verb-start"),
                Message = Loc.GetString("washing-machine-verb-start-message"),
                DoContactInteraction = false,
            });

            args.Verbs.Add(new InteractionVerb
            {
                Act = () => TakeOut(ent, user),
                Text = Loc.GetString("washing-machine-verb-take"),
                Message = Loc.GetString("washing-machine-verb-take-message"),
                DoContactInteraction = false,
            });
        }
    }

    /// <summary>
    /// Starts a cycle if the machine has laundry in it.
    /// </summary>
    public bool TryStartWash(Entity<WashingMachineComponent> ent, EntityUid user)
    {
        if (ent.Comp.Busy || !ent.Comp.HasItems)
            return false;

        ent.Comp.Busy = true;
        ent.Comp.CycleEnd = _timing.CurTime + ent.Comp.CycleTime;
        ent.Comp.NextUpdate = _timing.CurTime;

        _popup.PopupEntity(Loc.GetString("washing-machine-started"), ent.Owner, user);
        Dirty(ent.Owner, ent.Comp);
        return true;
    }

    private void TakeOut(Entity<WashingMachineComponent> ent, EntityUid user)
    {
        var container = _container.EnsureContainer<Container>(ent.Owner, ent.Comp.ContainerId);
        var coordinates = Transform(ent.Owner).Coordinates;

        foreach (var item in new List<EntityUid>(container.ContainedEntities))
        {
            _container.Remove(item, container);
            _transforms.SetCoordinates(item, coordinates);
        }

        RefreshState(ent);
    }

    private void Finish(EntityUid uid, WashingMachineComponent machine)
    {
        machine.Busy = false;
        machine.NextUpdate = TimeSpan.Zero;

        var container = _container.EnsureContainer<Container>(uid, machine.ContainerId);
        foreach (var item in container.ContainedEntities)
            _washing.Wash(item, 0f, 1f, washEquipment: false);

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
