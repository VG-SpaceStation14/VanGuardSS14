#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VanGuard.Economy.Components;
using Content.Server._VanGuard.Economy.Systems;
using Content.Server.VendingMachines;
using Content.Shared._VanGuard.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.PDA;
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
    private const string WalletProto = "ClothingWallet";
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

    private async Task<(EconomyAccountComponent Account, EntityUid Card)> SpawnForeignAccount(
        int balance = 1000,
        string name = "Foreign")
    {
        EconomyAccountComponent account = default!;
        EntityUid card = default;
        await Server.WaitPost(() =>
        {
            var bank = SEntMan.System<EconomyBankSystem>();
            var mindSys = SEntMan.System<SharedMindSystem>();
            var mind = mindSys.CreateMind(userId: null, name: name);
            bank.EnsureAccount(mind.Owner, mind.Comp);
            account = SEntMan.GetComponent<EconomyAccountComponent>(mind.Owner);
            bank.Deposit((mind.Owner, account), balance, "victim-funding");

            card = SEntMan.SpawnEntity(IdCardProto, SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = account.AccountId;
        });
        await RunTicks(3);
        return (account, card);
    }

    private async Task EquipWalletWithCard(EntityUid card)
    {
        EntityUid wallet = default;
        await Server.WaitPost(() =>
        {
            wallet = SEntMan.SpawnEntity(WalletProto, SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(SEntMan.System<ItemSlotsSystem>()
                .TryInsert(wallet, "wallet-id", card, SPlayer), Is.True);
        });
        await RunTicks(2);
        await PutInInventorySlot("id", wallet);
    }

    private async Task EquipPdaWithCard(EntityUid card)
    {
        EntityUid pda = default;
        await Server.WaitPost(() =>
        {
            pda = SEntMan.SpawnEntity("PassengerPDA", SEntMan.GetCoordinates(PlayerCoords));
        });
        await RunTicks(2);
        await Server.WaitPost(() =>
        {
            var accountId = SEntMan.GetComponent<IdCardComponent>(card).BankAccountId;
            Assert.That(accountId, Is.Not.Null);
            var pdaComp = SEntMan.GetComponent<PdaComponent>(pda);
            var contained = pdaComp.ContainedId;
            Assert.That(contained, Is.Not.Null, "PassengerPDA must start with an ID card");
            SEntMan.GetComponent<IdCardComponent>(contained!.Value).BankAccountId = accountId;
        });
        await RunTicks(2);
        await PutInInventorySlot("id", pda);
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

    /// <summary>
    ///     Like AttemptPurchase, but returns the observed (stockDelta, balanceDelta)
    ///     so the caller can assert each dimension independently.
    /// </summary>
    private async Task<(int stockDelta, int balanceDelta)> AttemptPurchaseObserved()
    {
        var beforeStock = 0;
        var beforeBalance = 0;
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<VendingMachineComponent>(_vendingMachine);
            beforeStock = (int)comp.Inventory[_itemId].Amount;
            beforeBalance = _account.Balance;
        });

        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<VendingMachineSystem>();
            sys.TryEjectVendorItem(_vendingMachine, InventoryType.Regular, _itemId, throwItem: false,
                user: SPlayer);
        });

        await RunTicks(120);

        var afterStock = 0;
        var afterBalance = 0;
        await Server.WaitAssertion(() =>
        {
            afterStock = (int)SEntMan.GetComponent<VendingMachineComponent>(_vendingMachine).Inventory[_itemId].Amount;
            afterBalance = _account.Balance;
        });

        return (beforeStock - afterStock, beforeBalance - afterBalance);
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

    /// <summary>
    ///     A card held in the active hand charges the card's account even if it is
    ///     a different person's card. A second "victim" mind with its own bank
    ///     account is created (without a session). The buyer picks up the
    ///     victim's card in the active hand and buys from the vending machine -
    ///     the victim's account is debited, the buyer's account is left
    ///     untouched.
    /// </summary>
    [Test]
    public async Task PurchasePaysFromOtherPlayersCardWhenHeldInHand()
    {
        await SetupBuyerWithAccount(500);

        // Create a separate victim mind + bank account. The mind has no
        // session attached, but it owns its own EconomyAccountComponent which
        // is exactly what TryFindAccountById needs.
        EconomyAccountComponent victimAccount = default!;
        var victimBalance = 1000;
        EntityUid victimCard = default;

        await Server.WaitPost(() =>
        {
            var bank = SEntMan.System<EconomyBankSystem>();
            var mindSys = SEntMan.System<SharedMindSystem>();

            var mind = mindSys.CreateMind(userId: null, name: "victim");
            var victimMind = mind.Owner;
            bank.EnsureAccount(victimMind, mind.Comp);
            victimAccount = SEntMan.GetComponent<EconomyAccountComponent>(victimMind);
            bank.Deposit(new Entity<EconomyAccountComponent>(victimMind, victimAccount),
                victimBalance, "victim-funding");

            victimCard = SEntMan.SpawnEntity(IdCardProto, SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.GetComponent<IdCardComponent>(victimCard).BankAccountId = victimAccount.AccountId;
        });
        await RunTicks(5);

        // Pick up the victim's card in the active hand.
        await PutInHand(victimCard);

        var buyerBalanceBefore = 0;
        await Server.WaitAssertion(() => buyerBalanceBefore = _account.Balance);

        // Verify the card resolved by the vending machine is the victim's card, then
        // attempt the purchase. Use the observed helper because AttemptPurchase asserts
        // on the buyer's own balance, which is not what gets debited here.
        await Server.WaitAssertion(() =>
        {
            var idSys = SEntMan.System<SharedIdCardSystem>();
            Assert.That(idSys.TryFindIdCard(SPlayer, out var ic), Is.True);
            Assert.That(ic!.Value.Comp.BankAccountId, Is.EqualTo(victimAccount.AccountId),
                "The active-hand card must be the victim's card.");
        });

        var (stockDelta, _) = await AttemptPurchaseObserved();
        Assert.That(stockDelta, Is.EqualTo(1),
            "The vending machine must dispense exactly one item.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_account.Balance, Is.EqualTo(buyerBalanceBefore),
                "The buyer's own account must not be debited when paying with someone else's card.");
            Assert.That(victimAccount.Balance, Is.EqualTo(victimBalance - _itemPrice),
                "The card owner's account must be debited exactly by the price.");
        });
    }

    /// <summary>
    ///     When the card in the active hand is the player's own card (the
    ///     typical case), the payment still comes from the card's account which
    ///     happens to be the player's mind account.
    /// </summary>
    [Test]
    public async Task PurchasePaysFromOwnCardWhenHeldInHand()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();
        await PutInHand(card);

        var before = 0;
        await Server.WaitAssertion(() => before = _account.Balance);
        Assert.That(await AttemptPurchase(), Is.True);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_account.Balance, Is.EqualTo(before - _itemPrice),
                "The buyer's own account must be debited when the card in hand is bound to it.");
        });
    }
    [Test]
    public async Task PurchaseSucceedsWithIdCardInWallet()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();
        await EquipWalletWithCard(card);

        Assert.That(await AttemptPurchase(), Is.True,
            "A card inside a wallet in the ID slot must authorize and charge that card's account.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(_account.Balance, Is.EqualTo(400));
        });
    }

    [Test]
    public async Task PurchaseSucceedsWithIdCardInPda()
    {
        await SetupBuyerWithAccount(500);
        var card = await SpawnCardAndBind();
        await EquipPdaWithCard(card);

        Assert.That(await AttemptPurchase(), Is.True,
            "A card inside a PDA in the ID slot must authorize and charge that card's account.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(_account.Balance, Is.EqualTo(400));
        });
    }

    [Test]
    public async Task PurchasePaysFromForeignCardInIdSlot()
    {
        await SetupBuyerWithAccount(500);
        var (foreign, card) = await SpawnForeignAccount(1000);
        await PutInInventorySlot("id", card);

        var buyerBefore = 0;
        await Server.WaitAssertion(() => buyerBefore = _account.Balance);

        var (stockDelta, _) = await AttemptPurchaseObserved();
        Assert.That(stockDelta, Is.EqualTo(1));

        await Server.WaitAssertion(() =>
        {
            Assert.That(foreign.Balance, Is.EqualTo(1000 - _itemPrice),
                "A foreign card in the ID slot must charge the card's account, not the holder's mind account.");
            Assert.That(_account.Balance, Is.EqualTo(buyerBefore),
                "The holder's own account must stay untouched.");
        });
    }

    [Test]
    public async Task PurchasePaysFromForeignCardInWallet()
    {
        await SetupBuyerWithAccount(500);
        var (foreign, card) = await SpawnForeignAccount(1000);
        await EquipWalletWithCard(card);

        var buyerBefore = 0;
        await Server.WaitAssertion(() => buyerBefore = _account.Balance);

        var (stockDelta, _) = await AttemptPurchaseObserved();
        Assert.That(stockDelta, Is.EqualTo(1));

        await Server.WaitAssertion(() =>
        {
            Assert.That(foreign.Balance, Is.EqualTo(1000 - _itemPrice),
                "A foreign card inside a wallet must charge the card's account, not the holder's mind account.");
            Assert.That(_account.Balance, Is.EqualTo(buyerBefore),
                "The holder's own account must stay untouched.");
        });
    }

}
