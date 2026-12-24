using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server._VanGuard.Economy.Systems;
using Content.Server.VendingMachines.Components;
using Content.Server.Vocalization.Systems;
using Content.Shared.Cargo;
// VG-Tweak Start: needed to hand vended items to the buyer
using Content.Shared._VanGuard.Animation.ItemMove;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Map;
// VG-Tweak End
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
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
    // VG-Tweak Start: UI system used to push the buyer's balance to the open vending UI
    [Dependency] private UserInterfaceSystem _ui = default!;
    // VG-Tweak End
    // VG-Tweak Start: hand the vended item directly to the buyer's free hand with an animation
    [Dependency] private SharedHandsSystem _handsSystem = default!;
    [Dependency] private SharedItemMoveAnimationSystem _itemAnimations = default!;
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
            // VG-Tweak Start: clear the stashed buyer along with the other transient eject state.
            ejectComponent.NextBuyer = null;
            // VG-Tweak End
            return;
        }

        // Default spawn coordinates
        var xform = Transform(uid);
        var spawnCoordinates = xform.Coordinates;

        // Make sure the wallvends spawn outside of the wall.
        if (TryComp<WallMountComponent>(uid, out var wallMountComponent))
        {
            var offset = (wallMountComponent.Direction + xform.LocalRotation - Math.PI / 2).ToVec() * WallVendEjectDistanceFromWall;
            spawnCoordinates = spawnCoordinates.Offset(offset);
        }

        // VG-Tweak Start: if a known buyer has a free hand, hand them the item directly and
        // play the existing ItemMove animation so it visibly flies from the machine to them.
        // Falls back to the original world-spawn / throw behaviour otherwise, so no items are
        // lost and other ejection paths (force, no buyer, full hands) keep working.
        var handedOut = false;
        var buyer = ejectComponent.NextBuyer;
        if (!forceEject && buyer is { } buyerUid && Exists(buyerUid) && TryComp<HandsComponent>(buyerUid, out var hands))
        {
            if (_handsSystem.TryGetEmptyHand((buyerUid, hands), out _))
            {
                var spawned = Spawn(item, spawnCoordinates);
                if (_handsSystem.TryPickupAnyHand(buyerUid, spawned, handsComp: hands))
                {
                    // Spawn the visual at the vending machine's origin so the pickup animation
                    // travels from the machine to the buyer instead of popping in the hand.
                    _itemAnimations.Play(spawned,
                        ItemMoveAnimationKind.Pickup,
                        new EntityCoordinates(uid, Vector2.Zero),
                        Transform(buyerUid).Coordinates,
                        xform.LocalRotation,
                        buyerUid,
                        Vector2.Zero);
                    handedOut = true;
                }
            }
        }

        if (!handedOut)
        {
            var ent = Spawn(item, spawnCoordinates);

            if (ejectComponent.ThrowNextItem)
            {
                var range = ejectComponent.NonLimitedEjectRange;
                var direction = new Vector2(_random.NextFloat(-range, range), _random.NextFloat(-range, range));
                _throwingSystem.TryThrow(ent, direction, ejectComponent.NonLimitedEjectForce);
            }
        }
        // VG-Tweak End

        ejectComponent.NextItemToEject = null;
        ejectComponent.ThrowNextItem = false;
        // VG-Tweak Start: buyer has either received the item or fallen back to world spawn.
        ejectComponent.NextBuyer = null;
        // VG-Tweak End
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

    /// <remarks>
    /// NOTE: Repairing only raises DamageChangedEvent, not DamageDealt.
    /// </remarks>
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

    // VG-Tweak Start
    /// <summary>
    ///     Charges the account belonging to the physical ID card the buyer is
    ///     presenting. The card is resolved through the native ID card resolver
    ///     (active hand, inventory 'id' slot, PDA while it is in the ID slot, or
    ///     a wallet holding the card in a generic ID holder), so every accepted
    ///     presentation path uses the same card-account rule.
    ///
    ///     The card always determines the charged account. The buyer's mind is
    ///     never used as a fallback, and a foreign card charges its own account
    ///     (the card owner's money) just as a card held in the active hand does.
    /// </summary>
    // VG-Tweak End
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
        if (!_bank.TryGetPresentedAccount(buyer, out _, out var account))
        {
            Popup.PopupEntity(Loc.GetString("vending-machine-component-no-balance"), uid, buyer);
            return false;
        }

        if (!_bank.Withdraw(account, price, "vending-purchase", GetNetEntity(uid), entry.ID))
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
        // VG-Tweak Start: surface the balance of the account belonging to the
        // card the buyer is presenting. Without a card we send -1 so the UI can
        // show "no card" instead of falling back to the buyer's mind account.
        var balance = -1;
        if (_bank.TryGetPresentedAccount(buyer, out _, out var account))
            balance = account.Comp.Balance;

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
            // VG-Tweak Start: forceEject (e.g. EMP random eject) has no buyer, so make sure
            // any stale buyer stashed from a previous normal eject is cleared.
            ejectComponent.NextBuyer = null;
            // VG-Tweak End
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
