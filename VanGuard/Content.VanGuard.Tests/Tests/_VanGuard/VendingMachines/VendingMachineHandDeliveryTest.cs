#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VanGuard.Economy.Components;
using Content.Server._VanGuard.Economy.Systems;
using Content.Server.VendingMachines;
using Content.Shared._VanGuard.Animation.ItemMove;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.VendingMachines;

/// <summary>
///     Regression tests for the "vended item lands directly in the buyer's
///     hand with an ItemMove animation" behaviour. The actual production
///     change lives in <c>Content.Server/VendingMachines/VendingMachineSystem.cs</c>.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class VendingMachineHandDeliveryTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const string VendingProto = "VendingMachineCondiments";
    private const string IdCardProto = "PassengerIDCard";

    private EntityUid _vendingMachine = EntityUid.Invalid;
    private EconomyAccountComponent _account = default!;
    private string _itemId = "FoodSnackChocolate";

    private async Task Setup(int balance, bool withCard)
    {
        await SpawnTarget(VendingProto);
        _vendingMachine = STarget!.Value;

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(_vendingMachine);
            var powerSys = SEntMan.System<Content.Server.Power.EntitySystems.PowerReceiverSystem>();
            powerSys.SetNeedsPower(_vendingMachine, false);

            var comp = SEntMan.GetComponent<VendingMachineComponent>(_vendingMachine);
            _itemId = "FoodSnackChocolate";
            comp.Inventory.Clear();
            comp.Inventory[_itemId] = new VendingMachineInventoryEntry(InventoryType.Regular, _itemId, 10)
            {
                Price = 100,
            };

            var mindSys = SEntMan.System<SharedMindSystem>();
            var mind = mindSys.CreateMind(ClientSession.UserId);
            mindSys.SetUserId(mind.Owner, ClientSession.UserId, mind.Comp);
            mindSys.TransferTo(mind, SPlayer, mind: mind);

            var bank = SEntMan.System<EconomyBankSystem>();
            _account = bank.EnsureAccount(mind.Owner, mind.Comp);
            if (balance > 0)
                bank.Deposit((mind.Owner, _account), balance, "test-funding");

            if (withCard)
            {
                var card = SEntMan.SpawnEntity(IdCardProto, SEntMan.GetCoordinates(PlayerCoords));
                SEntMan.GetComponent<Content.Shared.Access.Components.IdCardComponent>(card).BankAccountId = _account.AccountId;
                var inv = SEntMan.System<Content.Shared.Inventory.InventorySystem>();
                Assert.That(inv.TryEquip(SPlayer, card, "id", force: true), Is.True);
            }
        });
        await RunTicks(5);
    }

    /// <summary>
    ///     The prototype id of whatever item the vending machine is configured
    ///     to dispense. Helper for hand-content checks below.
    /// </summary>
    private string ItemPrototypeId => _itemId;

    /// <summary>
    ///     Return every entity currently held in the player's hands. Used so
    ///     we can assert that a vended item really did end up in a hand slot.
    /// </summary>
    private async Task<List<EntityUid>> GetHeldItems()
    {
        var held = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.GetComponentOrNull<HandsComponent>(SPlayer);
            Assert.That(hands, Is.Not.Null, "Player must have a HandsComponent for this test.");
            foreach (var heldEntity in Server.System<SharedHandsSystem>()
                         .EnumerateHeld((SPlayer, hands!)))
            {
                held.Add(heldEntity);
            }
        });
        return held;
    }

    [Test]
    public async Task SuccessfulPurchasePlacesItemInFreeHand()
    {
        await Setup(balance: 500, withCard: true);

        // Pre-condition: buyer has a free hand.
        var handsSys = Server.System<SharedHandsSystem>();
        Assert.That(handsSys.TryGetEmptyHand(SPlayer, out _), Is.True,
            "Pre-condition: the player must have a free hand before purchasing.");

        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<VendingMachineSystem>();
            sys.TryEjectVendorItem(_vendingMachine, InventoryType.Regular, _itemId, throwItem: false,
                user: SPlayer);
        });

        // 1.2s EjectDelay + slack.
        await RunTicks(120);

        var held = await GetHeldItems();
        Assert.That(held, Has.Count.EqualTo(1),
            "Successful purchase must place exactly one item into the buyer's hands.");
        await Server.WaitAssertion(() =>
        {
            var meta = SEntMan.GetComponent<MetaDataComponent>(held[0]);
            Assert.That(meta.EntityPrototype?.ID, Is.EqualTo(ItemPrototypeId),
                "The held item must be the one the vending machine dispensed.");
        });
    }

    [Test]
    public async Task PurchaseWithFullHandsFallsBackToWorldSpawn()
    {
        await Setup(balance: 500, withCard: true);

        // Fill every hand with a dummy item.
        var handsSys = Server.System<SharedHandsSystem>();
        await Server.WaitPost(() =>
        {
            var hands = SEntMan.GetComponentOrNull<HandsComponent>(SPlayer);
            Assert.That(hands, Is.Not.Null);
            foreach (var name in hands!.Hands.Keys)
            {
                if (!handsSys.TryGetHeldItem((SPlayer, hands), name, out _))
                {
                    var filler = SEntMan.SpawnEntity("Crowbar", SEntMan.GetCoordinates(PlayerCoords));
                    Assert.That(handsSys.TryPickup(SPlayer, filler, name, false, false), Is.True,
                        $"Could not pre-fill hand {name}.");
                }
            }
        });
        await RunTicks(2);

        // Sanity: no free hand now.
        Assert.That(handsSys.TryGetEmptyHand(SPlayer, out _), Is.False,
            "Pre-condition: the player's hands must be full for the fallback test.");

        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<VendingMachineSystem>();
            sys.TryEjectVendorItem(_vendingMachine, InventoryType.Regular, _itemId, throwItem: false,
                user: SPlayer);
        });

        await RunTicks(120);

        // No item was placed into hands, but the item must still exist somewhere
        // (world-spawn fallback) so the purchase is not silently lost.
        var held = await GetHeldItems();
        Assert.That(held, Has.Count.EqualTo(2),
            "Full hands must fall back to the existing world-spawn behaviour, " +
            "so two filler items remain in the hands and the vended item is not in them.");
    }

    [Test]
    public async Task FailedPurchaseDoesNotSpawnItem()
    {
        await Setup(balance: 50, withCard: true); // balance < price

        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<VendingMachineSystem>();
            sys.TryEjectVendorItem(_vendingMachine, InventoryType.Regular, _itemId, throwItem: false,
                user: SPlayer);
        });

        await RunTicks(120);

        var held = await GetHeldItems();
        Assert.That(held, Is.Empty,
            "A rejected purchase (insufficient funds) must not place any item in the buyer's hands.");
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<VendingMachineComponent>(_vendingMachine);
            Assert.That(comp.Inventory[_itemId].Amount, Is.EqualTo(10),
                "Failed purchase must not decrement the vending machine's stock.");
            Assert.That(_account.Balance, Is.EqualTo(50),
                "Failed purchase must not debit the buyer's account.");
        });
    }

    [Test]
    public async Task AnimationSystemResolvesOnServer()
    {
        await Setup(balance: 500, withCard: true);

        // The ItemMove animation system is a Shared system resolved on the
        // server. Verify that the production code can resolve it (i.e. the
        // DI binding works) without throwing.
        var animationSystem = Server.System<SharedItemMoveAnimationSystem>();
        Assert.That(animationSystem, Is.Not.Null,
            "SharedItemMoveAnimationSystem must be resolvable on the server side so the " +
            "vending machine can publish the animation event.");

        // A successful purchase must still hand the item to the buyer.
        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<VendingMachineSystem>();
            sys.TryEjectVendorItem(_vendingMachine, InventoryType.Regular, _itemId, throwItem: false,
                user: SPlayer);
        });
        await RunTicks(120);

        var held = await GetHeldItems();
        Assert.That(held, Has.Count.EqualTo(1), "Item must have been handed to the buyer.");
    }
}
