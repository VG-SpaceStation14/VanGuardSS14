#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VanGuard.Economy.Components;
using Content.Server._VanGuard.Economy.Systems;
using Content.Server.VendingMachines;
using Content.Shared._VanGuard.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using NUnit.Framework;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.VendingMachines;

/// <summary>
///     Regression tests for the vending machine payment flow. The actual production
///     change lives in <c>Content.Server/VendingMachines/VendingMachineSystem.cs</c>
///     and requires a physical ID card to authorize the purchase.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class VendingMachinePaymentTest : InteractionTest
{
    /// <summary>
    ///     Use a real human mob instead of the bare InteractionTestMob so that the
    ///     'id' inventory slot actually exists. InteractionTestMob is minimal and
    ///     has no inventory slots, so TryEquip(..., "id") would always fail.
    /// </summary>
    protected override string PlayerPrototype => "MobHuman";

    /// <summary>
    ///     The vending machine prototype we drive purchases from. <c>VendingMachine</c>
    ///     itself is abstract, so we spawn the cheapest concrete vending machine.
    /// </summary>
    private const string VendingProto = "VendingMachineCondiments";

    private const string IdCardProto = "PassengerIDCard";
    private const string WalletProto = "Wallet";
    private const string BackpackProto = "ClothingBackpack";

    private EntityUid _vendingMachine;
    private EntityUid _mind;
    private EconomyAccountComponent _account = default!;

    private string _itemId = "FoodSnackChocolate";
    private int _itemPrice;

    /// <summary>
    ///     Build a vending machine with a single priced entry and a buyer with a
    ///     freshly created mind/account. Caller can decorate the world further
    ///     before triggering the purchase.
    /// </summary>
    private async Task SetupBuyerWithAccount(int balance)
    {
        await SpawnTarget(VendingProto);
        _vendingMachine = STarget!.Value;

        await Server.WaitPost(() =>
        {
            // The vending machine must be powered so TryEjectVendorItem actually calls
            // TryCharge; without power the eject path is short-circuited.
            SEntMan.EnsureComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(_vendingMachine);
            var powerSys = SEntMan.System<Content.Server.Power.EntitySystems.PowerReceiverSystem>();
            powerSys.SetNeedsPower(_vendingMachine, false);

            // Pin the prototype's price to something concrete and add a single
            // entry so the test does not depend on vanilla vending inventories.
            var comp = SEntMan.GetComponent<VendingMachineComponent>(_vendingMachine);
            _itemPrice = 100;
            _itemId = "FoodSnackChocolate";
            comp.Inventory.Clear();
            comp.Inventory[_itemId] = new VendingMachineInventoryEntry(InventoryType.Regular, _itemId, 10)
            {
                Price = _itemPrice,
            };

            var mindSys = SEntMan.System<SharedMindSystem>();
            var mind = mindSys.CreateMind(ClientSession.UserId);
            _mind = mind.Owner;
            mindSys.SetUserId(mind.Owner, ClientSession.UserId, mind.Comp);
            mindSys.TransferTo(mind, SPlayer, mind: mind);

            var bank = SEntMan.System<EconomyBankSystem>();
            _account = bank.EnsureAccount(_mind, mind.Comp);
            if (balance > 0)
                bank.Deposit((_mind, _account), balance, "test-funding");
        });
        await RunTicks(5);
    }

    private async Task<EntityUid> SpawnCardAndBind(string? proto = null)
    {
        var card = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            card = SEntMan.SpawnEntity(proto ?? IdCardProto, SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = _account.AccountId;
        });
        await RunTicks(2);
        return card;
    }

    private async Task PutInHand(EntityUid item)
    {
        await Server.WaitPost(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(SPlayer, item), Is.True);
        });
        await RunTicks(2);
    }

    private async Task PutInInventorySlot(string slot, EntityUid item)
    {
        await Server.WaitPost(() =>
        {
            var inv = SEntMan.System<InventorySystem>();
            Assert.That(inv.TryGetSlotEntity(SPlayer, slot, out _), Is.False,
                $"Pre-condition failed: {slot} slot must be empty.");
            Assert.That(inv.TryEquip(SPlayer, item, slot, force: true), Is.True,
                $"Could not equip the item into the {slot} slot.");
        });
        await RunTicks(2);
    }

    /// <summary>
    ///     Try to buy a single item and report whether the machine dispensed one
    ///     AND debited the buyer's account.
    /// </summary>
    private async Task<bool> AttemptPurchase()
    {
        var before = 0;
        var beforeStock = 0;
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<VendingMachineComponent>(_vendingMachine);
            beforeStock = (int)comp.Inventory[_itemId].Amount;
            before = _account.Balance;
        });

        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<VendingMachineSystem>();
            sys.TryEjectVendorItem(_vendingMachine, InventoryType.Regular, _itemId, throwItem: false,
                user: SPlayer);
        });

        // 1.2s EjectDelay + slack.
        await RunTicks(120);

        var after = 0;
        var afterStock = 0;
        await Server.WaitAssertion(() =>
        {
            after = _account.Balance;
            var comp = SEntMan.GetComponent<VendingMachineComponent>(_vendingMachine);
            afterStock = (int)comp.Inventory[_itemId].Amount;
        });

        return afterStock == beforeStock - 1 && after == before - _itemPrice;
    }

    [Test]
    public async Task PurchaseSucceedsWithIdCardInIdSlot()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();
        await PutInInventorySlot("id", card);

        // sanity-check: the card really is in the slot and bound to the buyer's account.
        await Server.WaitAssertion(() =>
        {
            var inv = SEntMan.System<InventorySystem>();
            Assert.That(inv.TryGetSlotEntity(SPlayer, "id", out var inSlot), Is.True);
            Assert.That(inSlot, Is.EqualTo(card));
            var id = SEntMan.GetComponent<IdCardComponent>(card);
            Assert.That(id.BankAccountId, Is.EqualTo(_account.AccountId));
        });

        Assert.That(await AttemptPurchase(), Is.True,
            "Purchase with a card in the 'id' slot must dispense the item and debit the account.");
    }

    [Test]
    public async Task PurchaseSucceedsWithIdCardInHand()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();
        await PutInHand(card);

        Assert.That(await AttemptPurchase(), Is.True,
            "Purchase with the card in the active hand must dispense the item and debit the account.");
    }

    [Test]
    public async Task PurchaseRejectedWhenMindHasBankAccountButNoCard()
    {
        await SetupBuyerWithAccount(500);

        // No card is spawned. The mind owns the account, but there is no physical
        // ID card to authorise the purchase.
        Assert.That(await AttemptPurchase(), Is.False,
            "Without a physical ID card the vending machine must not dispense the item, " +
            "even though the buyer's mind owns the bank account.");
    }

    [Test]
    public async Task PurchaseRejectedWhenInsufficientFunds()
    {
        await SetupBuyerWithAccount(50); // < 100
        var card = await SpawnCardAndBind();
        await PutInInventorySlot("id", card);

        Assert.That(await AttemptPurchase(), Is.False,
            "With a valid card but insufficient funds the vending machine must not dispense the item.");
    }

    [Test]
    public async Task PurchaseRejectedWhenCardIsInsideBackpack()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();

        EntityUid backpack = default!;
        await Server.WaitPost(() =>
        {
            backpack = SEntMan.SpawnEntity(BackpackProto, SEntMan.GetCoordinates(PlayerCoords));
            var inv = SEntMan.System<InventorySystem>();
            Assert.That(inv.TryEquip(SPlayer, backpack, "back", force: true), Is.True);
            // Drop the card into the backpack's storage container (not a slot).
            var containers = SEntMan.System<SharedContainerSystem>();
            var storage = containers.GetContainer(backpack, "storagebase");
            Assert.That(containers.Insert(card, storage), Is.True);
        });
        await RunTicks(5);

        Assert.That(await AttemptPurchase(), Is.False,
            "An ID card inside a regular backpack is not a valid payment source.");
    }

    [Test]
    public async Task PurchaseRejectedWhenCardHasNoBankAccountId()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = null;
        });
        await RunTicks(2);
        await PutInInventorySlot("id", card);

        Assert.That(await AttemptPurchase(), Is.False,
            "A card without BankAccountId must not authorise the purchase.");
    }

    [Test]
    public async Task PurchaseDebitsTheExactAccountBoundToTheCard()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();
        await PutInInventorySlot("id", card);

        var before = _account.Balance;
        Assert.That(await AttemptPurchase(), Is.True);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_account.Balance, Is.EqualTo(before - _itemPrice),
                "The account bound to the presented card must be debited exactly by the price.");
            Assert.That(_account.History.Any(h => h.Reason == "vending-purchase"), Is.True,
                "The withdrawal must record a 'vending-purchase' transaction.");
        });
    }
}
