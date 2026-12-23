using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server._VanGuard.Economy.Components;
using Content.Server._VanGuard.Economy.Systems;
using Content.Server.VendingMachines.Components;
using Content.Server.Vocalization.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Cargo;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using Content.Shared.Wall;
// VG-Tweak Start: vending UI balance support
using Content.Shared._VanGuard.VendingMachines;
using Robust.Server.GameObjects;
// VG-Tweak End
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.VendingMachines;

public sealed partial class VendingMachineSystem : SharedVendingMachineSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private ThrowingSystem _throwingSystem = default!;
    [Dependency] private EconomyBankSystem _bank = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!; // VG-Tweak: require a physical ID card for payment
    [Dependency] private SharedHandsSystem _hands = default!; // VG-Tweak: detect the card held in the active hand
    // VG-Tweak Start: UI system used to push the buyer's balance to the open vending UI
    [Dependency] private UserInterfaceSystem _ui = default!;
    // VG-Tweak End

    private const float WallVendEjectDistanceFromWall = 1f;

    protected override bool ShouldThrowVendItem(Entity<VendingMachineEjectComponent> entity)
    {
        return HasComp<VendingMachineShootComponent>(entity.Owner);
    }

    protected override void EjectItem(Entity<VendingMachineComponent?, VendingMachineEjectComponent?> entity, bool forceEject = false)
    {
        if (!Resolve(entity.Owner, ref entity.Comp1, ref entity.Comp2))
            return;

        var uid = entity.Owner;
        var ejectComponent = entity.Comp2;

        if (ejectComponent.NextItemToEject is not { } item)
        {
            ejectComponent.ThrowNextItem = false;
            return;
        }

        // Default spawn coordinates
        var xform = Transform(uid);
        var spawnCoordinates = xform.Coordinates;

        //Make sure the wallvends spawn outside of the wall.
        if (TryComp<WallMountComponent>(uid, out var wallMountComponent))
        {
            var offset = (wallMountComponent.Direction + xform.LocalRotation - Math.PI / 2).ToVec() * WallVendEjectDistanceFromWall;
            spawnCoordinates = spawnCoordinates.Offset(offset);
        }

        var ent = Spawn(item, spawnCoordinates);

        if (ejectComponent.ThrowNextItem)
        {
            var range = ejectComponent.NonLimitedEjectRange;
            var direction = new Vector2(_random.NextFloat(-range, range), _random.NextFloat(-range, range));
            _throwingSystem.TryThrow(ent, direction, ejectComponent.NonLimitedEjectForce);
        }

        ejectComponent.NextItemToEject = null;
        ejectComponent.ThrowNextItem = false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = Timing.CurTime;
        var dispenseOnHitQuery = EntityQueryEnumerator<VendingMachineDispenseOnHitComponent>();
        while (dispenseOnHitQuery.MoveNext(out _, out var dispenseOnHit))
        {
            if (dispenseOnHit.NextDispenseTime is not { } nextDispenseTime || curTime <= nextDispenseTime)
                continue;

            dispenseOnHit.NextDispenseTime = null;
        }

        var disabled = EntityQueryEnumerator<EmpDisabledComponent, VendingMachineComponent, VendingMachineEjectComponent>();
        while (disabled.MoveNext(out var uid, out _, out var comp, out var eject))
        {
            if (eject.NextEmpEject >= curTime) continue;

            EjectRandom((uid, comp, eject), true, false);
            eject.NextEmpEject += (5 * eject.EjectDelay);
        }
    }

    [SubscribeLocalEvent]
    private void OnVendingPrice(Entity<VendingMachineComponent> entity, ref PriceCalculationEvent args)
    {
        var price = 0.0;

        foreach (var entry in entity.Comp.Inventory.Values)
        {
            if (!ProtoMan.TryIndex<EntityPrototype>(entry.ID, out var proto))
            {
                Log.Error($"Unable to find entity prototype {entry.ID} on {ToPrettyString(entity)} vending.");
                continue;
            }

            price += entry.Amount * _pricing.GetEstimatedPrice(proto);
        }

        args.Price += price;
    }

    [SubscribeLocalEvent]
    private void OnDamageChanged(Entity<VendingMachineComponent> entity, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased && entity.Comp.Broken)
        {
            entity.Comp.Broken = false;
            Dirty(entity);
            return;
        }

        if (!TryComp<VendingMachineDispenseOnHitComponent>(entity.Owner, out var dispenseOnHit))
            return;

        if (entity.Comp.Broken || dispenseOnHit.CoolingDown || args.DamageDelta == null)
            return;

        if (!(args.DamageIncreased && args.DamageDelta.GetTotal() >= dispenseOnHit.Threshold) ||
            !_random.Prob(dispenseOnHit.Chance)) return;

        if (dispenseOnHit.NextDispenseDelay != null)
        {
            dispenseOnHit.NextDispenseTime = Timing.CurTime + dispenseOnHit.NextDispenseDelay.Value;
        }

        EjectRandom((entity.Owner, entity.Comp), throwItem: true, forceEject: true);
    }

    [SubscribeLocalEvent]
    private void OnSelfDispense(Entity<VendingMachineComponent> entity, ref VendingMachineSelfDispenseEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        EjectRandom((entity.Owner, entity.Comp), throwItem: true, forceEject: false);
    }

    [SubscribeLocalEvent]
    private void OnPriceCalculation(Entity<VendingMachineRestockComponent> entity, ref PriceCalculationEvent args)
    {
        List<double> priceSets = new();

        // Find the most expensive inventory and use that as the highest price.
        foreach (var vendingInventory in entity.Comp.CanRestock)
        {
            double total = 0;

            if (ProtoMan.TryIndex(vendingInventory, out VendingMachineInventoryPrototype? inventoryPrototype))
            {
                foreach (var (item, amount) in inventoryPrototype.EnumerateInventory(InventoryType.Regular))
                {
                    if (ProtoMan.TryIndex(item, out EntityPrototype? prototype))
                        total += _pricing.GetEstimatedPrice(prototype) * amount;
                }
            }

            priceSets.Add(total);
        }

        args.Price += priceSets.Max();
    }

    /// <summary>
    ///     The vending price of an item follows its estimated sale price
    ///     (which includes StaticPrice). A price floor keeps even cheap
    ///     consumables from being handed out for nothing.
    /// </summary>
    protected override int GetEntryPrice(EntityPrototype proto)
    {
        var price = (int)_pricing.GetEstimatedPrice(proto);
        return price > 0 ? price : 25;
    }

    /// <summary>
    ///     Charges the buyer's personal bank account for the item, but only when
    ///     the buyer is presenting a physical ID card bound to that account.
    ///     The card is resolved through the existing SharedIdCardSystem resolver
    ///     (active hand, inventory 'id' slot, PDA id slot, generic id holder
    ///     slot inside a wallet, etc.) so the same rules as access checks apply.
    ///
    ///     Payment rules:
    ///     - A card held in the active hand charges the card's own account,
    ///       even if it is a different person's card (showing someone else's
    ///       card = paying with their money).
    ///     - A card stored in any other slot (id, wallet, PDA in inventory)
    ///       must be bound to the buyer's own mind account, because we treat
    ///       those slots as "the player's own card".
    ///     The purchase is rejected when no ID card is presented, when the
    ///     card is not bound to an account, or when the balance is insufficient.
    /// </summary>
    protected override bool TryCharge(
        EntityUid uid,
        EntityUid buyer,
        VendingMachineInventoryEntry entry,
        VendingMachineComponent component)
    {
        var price = entry.Price;
        if (price <= 0 || component.AllForFree)
            return true;

        // VG-Tweak Start: require a physical ID card to authorize the purchase.
        if (!_idCard.TryFindIdCard(buyer, out var idCard)
            || string.IsNullOrWhiteSpace(idCard.Comp.BankAccountId))
        {
            Popup.PopupEntity(Loc.GetString("vending-machine-component-no-balance"), uid, buyer);
            return false;
        }

        // A card held in the active hand is "presented", so charge the card's own
        // account even if it belongs to someone else. TryFindIdCard already
        // returns the active-hand card first when one exists, so we can
        // detect that case by looking up the active item directly.
        EntityUid? held = null;
        if (_hands.GetActiveItem(buyer) is { } h)
            held = h;
        var cardInHand = held is { } heldNonNull
            && _idCard.TryGetIdCard(heldNonNull, out var heldId)
            && heldId.Owner == idCard.Owner;

        Entity<EconomyAccountComponent>? account = null;
        if (cardInHand)
        {
            // Charge the card's account directly. This is also the path used
            // when the buyer's mind is the card owner, since the mind account
            // and the card account share an id in that case.
            if (!_bank.TryFindAccountById(idCard.Comp.BankAccountId, out var cardAccount))
            {
                Popup.PopupEntity(Loc.GetString("vending-machine-component-no-balance"), uid, buyer);
                return false;
            }
            account = cardAccount;
        }
        else
        {
            // Card is stored in an inventory slot / wallet / PDA - treat it as
            // the player's own card. Require the card's account to match the
            // mind's account.
            if (!_bank.TryGetPlayerAccount(buyer, out var mindUid, out var mindAccount)
                || !string.Equals(mindAccount.AccountId, idCard.Comp.BankAccountId, StringComparison.Ordinal))
            {
                Popup.PopupEntity(Loc.GetString("vending-machine-component-no-balance"), uid, buyer);
                return false;
            }
            account = (mindUid, mindAccount);
        }

        var (accountUid, accountComp) = account.Value;
        if (!_bank.Withdraw((accountUid, accountComp), price, "vending-purchase", GetNetEntity(uid), entry.ID))
        {
            Popup.PopupEntity(Loc.GetString("vending-machine-component-no-balance"), uid, buyer);
            return false;
        }

        // push the updated balance to the buyer's vending UI
        SendBalance(uid, buyer);
        // VG-Tweak End

        return true;
    }

    // VG-Tweak Start: vending balance display
    [SubscribeLocalEvent]
    private void OnVendingUiOpened(Entity<VendingMachineComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not VendingMachineUiKey)
            return;

        SendBalance(ent, args.Actor);
    }

    private void SendBalance(EntityUid uid, EntityUid buyer)
    {
        // VG-Tweak Start: only surface the buyer's balance when they are presenting a
        // physical ID card bound to that account. Without a card we send -1 so the UI
        // can show "no card" instead of leaking the account balance to anyone who opens
        // the vending machine.
        var balance = -1;
        if (_idCard.TryFindIdCard(buyer, out var idCard)
            && !string.IsNullOrWhiteSpace(idCard.Comp.BankAccountId)
            && _bank.TryGetPlayerAccount(buyer, out _, out var account)
            && string.Equals(account.AccountId, idCard.Comp.BankAccountId, StringComparison.Ordinal))
        {
            balance = account.Balance;
        }

        _ui.ServerSendUiMessage(uid, VendingMachineUiKey.Key,
            new VendingMachineBalanceUpdateMessage(balance), buyer);
    }
    // VG-Tweak End

    [SubscribeLocalEvent]
    private void OnTryVocalize(Entity<VendingMachineComponent> ent, ref TryVocalizeEvent args)
    {
        args.Cancelled |= ent.Comp.Broken;
    }

    public void SetShooting(Entity<VendingMachineEjectComponent?> entity, bool canShoot)
    {
        if (!Resolve(entity.Owner, ref entity.Comp))
            return;

        if (canShoot)
            EnsureComp<VendingMachineShootComponent>(entity.Owner);
        else
            RemComp<VendingMachineShootComponent>(entity.Owner);
    }

    /// <summary>
    /// Sets the <see cref="VendingMachineComponent.Contraband"/> property of the vending machine.
    /// </summary>
    public void SetContraband(Entity<VendingMachineComponent> entity, bool contraband)
    {
        entity.Comp.Contraband = contraband;
        Dirty(entity);
    }

    /// <summary>
    /// Ejects a random item from the available stock. Will do nothing if the vending machine is empty.
    /// </summary>
    /// <param name="entity"></param>
    /// <param name="throwItem">Whether to throw the item in a random direction after dispensing it.</param>
    /// <param name="forceEject">Whether to skip the regular ejection checks and immediately dispense the item without animation.</param>
    public void EjectRandom(
        Entity<VendingMachineComponent?, VendingMachineEjectComponent?> entity,
        bool throwItem,
        bool forceEject = false)
    {
        if (!Resolve(entity.Owner, ref entity.Comp1, ref entity.Comp2))
            return;

        var uid = entity.Owner;
        var vendComponent = entity.Comp1;
        var ejectComponent = entity.Comp2;
        var availableItems = GetAvailableInventory(uid, vendComponent);
        if (availableItems.Count <= 0)
            return;

        var item = _random.Pick(availableItems);

        if (forceEject)
        {
            ejectComponent.NextItemToEject = item.ID;
            ejectComponent.ThrowNextItem = throwItem;
            var entry = GetEntry(uid, item.ID, item.Type, vendComponent);
            if (entry != null)
            {
                entry.Amount--;
                Dirty(uid, vendComponent);
                UpdateUI((uid, vendComponent));
            }

            EjectItem((uid, vendComponent, ejectComponent), forceEject);
        }
        else
        {
            TryEjectVendorItem(uid, item.Type, item.ID, throwItem, user: null, vendComponent: vendComponent, ejectComponent: ejectComponent);
        }
    }
}
