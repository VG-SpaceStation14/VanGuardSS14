using Content.Shared._VanGuard.Access.Components;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Implants;
using Content.Shared.Inventory;
using Content.Shared.VoiceMask;
using Robust.Shared.Containers;

namespace Content.Shared._VanGuard.Access.Systems;

/// <summary>
///     Shared behavior for entities that hold an ID card in a dedicated item slot.
///     The holder participates in native access collection and forwards inventory-relayed
///     events to its contained card.
/// </summary>
public sealed partial class IdCardHolderSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedJobStatusSystem _jobStatus = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<IdCardHolderComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<IdCardHolderComponent, EntInsertedIntoContainerMessage>(OnItemInserted);
        SubscribeLocalEvent<IdCardHolderComponent, EntRemovedFromContainerMessage>(OnItemRemoved);
        SubscribeLocalEvent<IdCardHolderComponent, GetAdditionalAccessEvent>(OnGetAdditionalAccess);
        SubscribeLocalEvent<IdCardHolderComponent, InventoryRelayedEvent<ChameleonControllerOutfitSelectedEvent>>(OnRelayedEvent);
        SubscribeLocalEvent<IdCardHolderComponent, InventoryRelayedEvent<VoiceMaskNameUpdatedEvent>>(OnRelayedEvent);
    }

    private void OnStartup(EntityUid uid, IdCardHolderComponent component, ComponentStartup args)
    {
        UpdateState(uid, component, updateJobStatus: false);
    }

    private void OnItemInserted(EntityUid uid, IdCardHolderComponent component, EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != component.SlotId)
            return;

        UpdateState(uid, component, updateJobStatus: true);
    }

    private void OnItemRemoved(EntityUid uid, IdCardHolderComponent component, EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != component.SlotId)
            return;

        UpdateState(uid, component, updateJobStatus: true);
    }

    private void OnGetAdditionalAccess(EntityUid uid, IdCardHolderComponent component, ref GetAdditionalAccessEvent args)
    {
        if (TryGetCard(uid, component, out var card))
            args.Entities.Add(card.Owner);
    }

    private void OnRelayedEvent<T>(Entity<IdCardHolderComponent> ent, ref InventoryRelayedEvent<T> args)
    {
        if (TryGetCard(ent.Owner, ent.Comp, out var card))
            RaiseLocalEvent(card.Owner, args);
    }

    private void UpdateState(EntityUid uid, IdCardHolderComponent component, bool updateJobStatus)
    {
        if (TryComp<AppearanceComponent>(uid, out _))
            _appearance.SetData(uid, IdCardHolderVisuals.HasCard, TryGetCard(uid, component, out _));

        // Notify client visuals even if the appearance value itself did not change.
        RaiseLocalEvent(uid, new IdCardHolderChangedEvent());

        if (updateJobStatus)
            _jobStatus.UpdateStatus(Transform(uid).ParentUid);
    }

    /// <summary>
    ///     Resolves the ID card currently stored in the holder's ID slot.
    /// </summary>
    private bool TryGetCard(EntityUid uid, IdCardHolderComponent component, out Entity<IdCardComponent> card)
    {
        card = default;

        if (!_itemSlots.TryGetSlot(uid, component.SlotId, out var slot) ||
            slot.Item is not { } item ||
            !TryComp(item, out IdCardComponent? idCard))
        {
            return false;
        }

        card = (item, idCard);
        return true;
    }
}
