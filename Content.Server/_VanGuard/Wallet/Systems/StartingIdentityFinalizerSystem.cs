using Content.Server._VanGuard.Wallet.Components;
using Content.Shared._VanGuard.Access.Components;
using Content.Shared._VanGuard.Loadouts;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Wallet.Systems;

/// <summary>
///     Normalizes the round-start identity layout for a spawned mob.
///     The existing job loadouts still grant a PDA with an ID card inside. After all gear and job
///     specials are applied, this system moves the ID card to the ID slot (or selected wallet),
///     tries the belt for the PDA, then pockets, then the backpack.
/// </summary>
public sealed partial class StartingIdentityFinalizerSystem : EntitySystem
{
    private const string IdSlot = "id";
    private const string BeltSlot = "belt";
    private const string BackSlot = "back";
    private const string PocketOneSlot = "pocket1";
    private const string PocketTwoSlot = "pocket2";

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StartingEquipmentFinalizedEvent>(OnStartingEquipmentFinalized);
    }

    private void OnStartingEquipmentFinalized(ref StartingEquipmentFinalizedEvent args)
    {
        var mob = args.Entity;

        if (HasComp<StartingIdentityFinalizedComponent>(mob))
            return;

        if (!TryComp<InventoryComponent>(mob, out _))
        {
            MarkFinalized(mob);
            return;
        }

        if (!_inventory.TryGetSlotEntity(mob, IdSlot, out var idItem) || idItem is null)
        {
            MarkFinalized(mob);
            return;
        }

        // A wallet in the ID slot means this mob was already normalized.
        if (HasComp<IdCardHolderComponent>(idItem.Value))
        {
            MarkFinalized(mob);
            return;
        }

        if (!_inventory.TryGetSlotContainer(mob, IdSlot, out var idContainer, out _))
        {
            MarkFinalized(mob);
            return;
        }

        EntityUid? pda = null;
        EntityUid? card = null;

        if (TryComp<PdaComponent>(idItem.Value, out var pdaComponent))
        {
            pda = idItem.Value;

            if (pdaComponent.ContainedId is { } containedCard &&
                TryComp<IdCardComponent>(containedCard, out _))
            {
                card = containedCard;
            }
        }
        else if (TryComp<IdCardComponent>(idItem.Value, out _))
        {
            card = idItem.Value;
        }
        else
        {
            MarkFinalized(mob);
            return;
        }

        // Detach the PDA/card from the ID slot without dropping it.
        if (!_container.Remove(idItem.Value, idContainer, reparent: true, force: true))
        {
            Log.Error($"Could not remove round-start ID item {ToPrettyString(idItem.Value)} from {ToPrettyString(mob)}.");
            MarkFinalized(mob);
            return;
        }

        if (pda is { } pdaUid && card is { } cardUid &&
            TryComp<PdaComponent>(pdaUid, out var removedPda))
        {
            if (removedPda.IdSlot.ContainerSlot is not { } cardSlot ||
                !_container.Remove(cardUid, cardSlot, reparent: true, force: true))
            {
                Log.Error($"Could not extract ID card from round-start PDA {ToPrettyString(pdaUid)} of {ToPrettyString(mob)}.");

                // Restore the old layout if possible. The card is still inside the PDA.
                if (!_inventory.TryEquip(mob, pdaUid, IdSlot, silent: true))
                    PlacePda(mob, pdaUid);

                MarkFinalized(mob);
                return;
            }
        }

        var selectedWallet = FindSelectedWallet(args.Loadout);
        var cardPlaced = false;

        if (selectedWallet != null)
        {
            cardPlaced = TrySpawnSelectedWallet(mob, selectedWallet, card);
        }

        // If no wallet was selected, or using the selected wallet failed, try the normal ID slot.
        if (!cardPlaced && card is { } idCard)
        {
            if (_inventory.TryEquip(mob, idCard, IdSlot, silent: true))
            {
                cardPlaced = true;
            }
            else
            {
                Log.Warning($"Could not equip the round-start ID card of {ToPrettyString(mob)} in the ID slot.");
                StoreItemSafely(mob, idCard);
            }
        }

        if (pda is { } movedPda)
            PlacePda(mob, movedPda);

        MarkFinalized(mob);
    }

    /// <summary>
    ///     Spawns the selected wallet and tries to put the ID card and the wallet in the ID slot.
    ///     Returns true when the ID card ended up in the ID slot.
    /// </summary>
    private bool TrySpawnSelectedWallet(EntityUid mob, WalletLoadoutEffect effect, EntityUid? card)
    {
        if (!ProtoMan.HasIndex<EntityPrototype>(effect.Wallet))
        {
            Log.Error($"Wallet loadout effect for {ToPrettyString(mob)} references an unknown prototype {effect.Wallet}.");
            return false;
        }

        var wallet = Spawn(effect.Wallet, Transform(mob).Coordinates);
        if (!TryComp<IdCardHolderComponent>(wallet, out var holder))
        {
            Log.Error($"Selected wallet prototype {effect.Wallet} has no {nameof(IdCardHolderComponent)}; storing it instead.");
            StoreItemSafely(mob, wallet);
            return false;
        }

        // Do not put a wallet without an ID card into the ID slot. Keep the selected item safe.
        if (card is not { } idCard)
        {
            StoreItemSafely(mob, wallet);
            return false;
        }

        if (!_itemSlots.TryInsert(wallet, holder.SlotId, idCard, null, excludeUserAudio: true))
        {
            Log.Error($"Could not insert the round-start ID card into wallet {ToPrettyString(wallet)} for {ToPrettyString(mob)}.");
            StoreItemSafely(mob, idCard);
            StoreItemSafely(mob, wallet);
            return false;
        }

        if (_inventory.TryEquip(mob, wallet, IdSlot, silent: true))
            return true;

        Log.Warning($"Could not equip wallet {ToPrettyString(wallet)} into the ID slot of {ToPrettyString(mob)}; storing it instead.");
        StoreItemSafely(mob, wallet);
        return false;
    }

    /// <summary>
    ///     Tries to move the PDA to the belt, then the pockets, then the backpack.
    ///     Never displaces an item selected by the player.
    /// </summary>
    private void PlacePda(EntityUid mob, EntityUid pda)
    {
        if (_inventory.TryEquip(mob, pda, BeltSlot, silent: true))
            return;

        if (_inventory.TryEquip(mob, pda, PocketOneSlot, silent: true))
            return;

        if (_inventory.TryEquip(mob, pda, PocketTwoSlot, silent: true))
            return;

        if (TryInsertIntoBackStorage(mob, pda))
            return;

        Log.Warning($"No free belt, pocket or backpack space for round-start PDA {ToPrettyString(pda)} on {ToPrettyString(mob)}.");
        StoreItemSafely(mob, pda);
    }

    private bool TryInsertIntoBackStorage(EntityUid mob, EntityUid item)
    {
        if (!_inventory.TryGetSlotEntity(mob, BackSlot, out var back) || back is null)
            return false;

        if (!TryComp<StorageComponent>(back.Value, out var storage))
            return false;

        return _storage.Insert(back.Value, item, out _, storageComp: storage, playSound: false);
    }

    /// <summary>
    ///     Last-resort placement. Prefers an empty pocket, then the backpack, the hands, and only
    ///     then drops the item next to the mob. The item is never deleted.
    /// </summary>
    private void StoreItemSafely(EntityUid mob, EntityUid item)
    {
        if (_inventory.TryEquip(mob, item, PocketOneSlot, silent: true))
            return;

        if (_inventory.TryEquip(mob, item, PocketTwoSlot, silent: true))
            return;

        if (TryInsertIntoBackStorage(mob, item))
            return;

        if (_hands.TryPickupAnyHand(mob, item, checkActionBlocker: false, animate: false))
            return;

        _transform.DropNextTo(item, mob);
        Log.Warning($"Round-start item {ToPrettyString(item)} had to be dropped next to {ToPrettyString(mob)} because no safe slot was available.");
    }

    private WalletLoadoutEffect? FindSelectedWallet(RoleLoadout? loadout)
    {
        if (loadout == null)
            return null;

        foreach (var (_, selectedLoadouts) in loadout.SelectedLoadouts)
        {
            foreach (var selected in selectedLoadouts)
            {
                if (!ProtoMan.TryIndex(selected.Prototype, out LoadoutPrototype? prototype))
                    continue;

                foreach (var effect in prototype.Effects)
                {
                    if (effect is WalletLoadoutEffect wallet)
                        return wallet;
                }
            }
        }

        return null;
    }

    private void MarkFinalized(EntityUid mob)
    {
        EnsureComp<StartingIdentityFinalizedComponent>(mob);
    }
}
