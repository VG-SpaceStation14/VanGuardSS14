#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VanGuard.Economy.Components;
using Content.Server._VanGuard.Economy.Systems;
using Content.Shared._VanGuard.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.Economy;

/// <summary>
///     Regression tests for the unified ATM card/PIN model. Every test drives
///     the server-side BUI messages directly; nothing trusts a client account id.
/// </summary>
[TestFixture]
public sealed class BankAtmAccessTest : InteractionTest
{
    private EntityUid _actorMind;
    private EconomyAccountComponent _actorAccount = default!;

    private async Task SetupActorAccount(int balance = 500)
    {
        var mindSystem = SEntMan.System<SharedMindSystem>();
        var bank = SEntMan.System<EconomyBankSystem>();
        await Server.WaitPost(() =>
        {
            var mind = mindSystem.CreateMind(ClientSession.UserId, "Actor");
            _actorMind = mind.Owner;
            mindSystem.SetUserId(mind.Owner, ClientSession.UserId, mind.Comp);
            mindSystem.TransferTo(mind, SPlayer, mind: mind);
            _actorAccount = bank.EnsureAccount(_actorMind, mind.Comp);
            if (balance > 0)
                bank.Deposit((_actorMind, _actorAccount), balance, "test-funding");
        });
        await RunTicks(2);
    }

    private async Task<(EntityUid Mind, EconomyAccountComponent Account, EntityUid Card)> CreateAccountWithCard(
        int balance,
        string name)
    {
        EntityUid mindUid = default;
        EntityUid card = default;
        EconomyAccountComponent account = default!;

        await Server.WaitPost(() =>
        {
            var bank = SEntMan.System<EconomyBankSystem>();
            var mind = SEntMan.System<SharedMindSystem>().CreateMind(userId: null, name: name);
            mindUid = mind.Owner;
            account = bank.EnsureAccount(mindUid, mind.Comp);
            if (balance > 0)
                bank.Deposit((mindUid, account), balance, "test-funding");

            card = SEntMan.SpawnEntity("PassengerIDCard", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = account.AccountId;
        });
        await RunTicks(2);
        return (mindUid, account, card);
    }

    private async Task<EntityUid> SpawnAtmAndCard(EntityUid card)
    {
        EntityUid atm = default;
        await Server.WaitPost(() =>
        {
            atm = SEntMan.SpawnEntity("BankATM", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(
                atm, BankAtmComponent.CardSlotId, card, SPlayer), Is.True);
        });
        await RunTicks(2);
        return atm;
    }

    private void Authorize(EntityUid atm, string pin, EntityUid actor)
    {
        SEntMan.EventBus.RaiseLocalEvent(atm, new BankAtmAuthMessage(pin) { Actor = actor });
    }

    private void Transact(EntityUid atm, int requestId, BankOperation operation, int amount, EntityUid actor)
    {
        SEntMan.EventBus.RaiseLocalEvent(atm,
            new BankAtmTransactionMessage(new BankTransactionRequest(requestId, operation, amount))
            {
                Actor = actor,
            });
    }

    [Test]
    public async Task AtmForeignCardWithCorrectPinChargesCardAccountOnly()
    {
        await SetupActorAccount();
        var (_, victimAccount, card) = await CreateAccountWithCard(500, "Victim");
        var atm = await SpawnAtmAndCard(card);

        await Server.WaitPost(() =>
        {
            Authorize(atm, victimAccount.Pin, SPlayer);
            Transact(atm, 1001, BankOperation.Withdraw, 100, SPlayer);

            Assert.That(victimAccount.Balance, Is.EqualTo(400),
                "the inserted card's account must be debited");
            Assert.That(_actorAccount.Balance, Is.EqualTo(500),
                "the actor's own account must not be touched");
        });
    }

    [Test]
    public async Task AtmForeignCardDepositCreditsCardAccount()
    {
        await SetupActorAccount();
        var (_, victimAccount, card) = await CreateAccountWithCard(500, "Victim");
        var atm = await SpawnAtmAndCard(card);

        await Server.WaitPost(() =>
        {
            var cash = SEntMan.SpawnEntity("SpaceCash100", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, cash), Is.True);
        });

        await Server.WaitPost(() =>
        {
            Authorize(atm, victimAccount.Pin, SPlayer);
            Transact(atm, 1010, BankOperation.Deposit, 100, SPlayer);

            Assert.That(victimAccount.Balance, Is.EqualTo(600),
                "cash deposited with the foreign card must be credited to that card's account");
            Assert.That(_actorAccount.Balance, Is.EqualTo(500),
                "the actor's own account must not be credited");
        });
    }

    [Test]
    public async Task AtmForeignCardWithWrongPinIsRejected()
    {
        await SetupActorAccount();
        var (_, victimAccount, card) = await CreateAccountWithCard(500, "Victim");
        var atm = await SpawnAtmAndCard(card);

        await Server.WaitPost(() =>
        {
            Authorize(atm, "0000", SPlayer);
            Transact(atm, 1002, BankOperation.Withdraw, 100, SPlayer);

            Assert.That(victimAccount.Balance, Is.EqualTo(500),
                "a wrong PIN must never authorize a card account");
            Assert.That(_actorAccount.Balance, Is.EqualTo(500));
        });
    }

    [Test]
    public async Task AtmEjectingCardInvalidatesTheOldSession()
    {
        await SetupActorAccount();
        var (_, victimAccount, card) = await CreateAccountWithCard(500, "Victim");
        var atm = await SpawnAtmAndCard(card);

        await Server.WaitPost(() =>
        {
            Authorize(atm, victimAccount.Pin, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(atm, new BankAtmEjectMessage { Actor = SPlayer });
            Transact(atm, 1003, BankOperation.Withdraw, 100, SPlayer);

            Assert.That(victimAccount.Balance, Is.EqualTo(500),
                "the previously authorized session must not survive card ejection");
            Assert.That(_actorAccount.Balance, Is.EqualTo(500));
        });
    }

    [Test]
    public async Task AtmCardSwapInvalidatesTheOldSession()
    {
        await SetupActorAccount();
        var (_, firstAccount, firstCard) = await CreateAccountWithCard(500, "First");
        var (_, secondAccount, secondCard) = await CreateAccountWithCard(500, "Second");
        var atm = await SpawnAtmAndCard(firstCard);

        await Server.WaitPost(() =>
        {
            Authorize(atm, firstAccount.Pin, SPlayer);
            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEjectToHands(atm, SEntMan.GetComponent<BankAtmComponent>(atm).CardSlot, SPlayer), Is.True);
            Assert.That(slots.TryInsert(atm, BankAtmComponent.CardSlotId, secondCard, SPlayer), Is.True);

            Transact(atm, 1004, BankOperation.Withdraw, 100, SPlayer);
            Assert.That(firstAccount.Balance, Is.EqualTo(500));
            Assert.That(secondAccount.Balance, Is.EqualTo(500),
                "a different inserted card must not inherit the previous authorization");

            Authorize(atm, secondAccount.Pin, SPlayer);
            Transact(atm, 1005, BankOperation.Withdraw, 100, SPlayer);
            Assert.That(firstAccount.Balance, Is.EqualTo(500));
            Assert.That(secondAccount.Balance, Is.EqualTo(400),
                "the newly inserted card must operate on its own account after re-authorization");
        });
    }

    [Test]
    public async Task AtmCardRebindingInvalidatesTheSession()
    {
        await SetupActorAccount();
        var (_, firstAccount, firstCard) = await CreateAccountWithCard(500, "First");
        var (_, secondAccount, _) = await CreateAccountWithCard(500, "Second");
        var atm = await SpawnAtmAndCard(firstCard);

        await Server.WaitPost(() =>
        {
            Authorize(atm, firstAccount.Pin, SPlayer);
            SEntMan.GetComponent<IdCardComponent>(firstCard).BankAccountId = secondAccount.AccountId;
            Transact(atm, 1006, BankOperation.Withdraw, 100, SPlayer);

            Assert.That(firstAccount.Balance, Is.EqualTo(500));
            Assert.That(secondAccount.Balance, Is.EqualTo(500),
                "changing the card binding must invalidate the authorization tied to the old account");
        });
    }

    [Test]
    public async Task AtmWithoutCardDoesNotFallBackToTheMindAccount()
    {
        await SetupActorAccount();
        EntityUid atm = default;
        await Server.WaitPost(() =>
        {
            atm = SEntMan.SpawnEntity("BankATM", SEntMan.GetCoordinates(TargetCoords));
            Authorize(atm, _actorAccount.Pin, SPlayer);
            Transact(atm, 1007, BankOperation.Withdraw, 100, SPlayer);

            Assert.That(_actorAccount.Balance, Is.EqualTo(500),
                "an empty ATM must never use the acting player's mind account");
        });
        await RunTicks(1);
    }

    [Test]
    public async Task AtmPinChangeRequiresSessionAndPersists()
    {
        await SetupActorAccount();
        var originalPin = _actorAccount.Pin;
        var newPin = originalPin == "4321" ? "1234" : "4321";
        var actorCard = await SpawnActorCard();
        var atm = await SpawnAtmAndCard(actorCard);

        await Server.WaitPost(() =>
        {
            Authorize(atm, originalPin, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(atm,
                new BankAtmChangePinMessage(newPin) { Actor = SPlayer });

            Assert.That(_actorAccount.Pin, Is.EqualTo(newPin));
            Assert.That(SEntMan.GetComponent<MindComponent>(_actorMind).MemoryEntries["character-info-memory-pin"],
                Is.EqualTo(newPin), "the character memory must reflect the new PIN");

            SEntMan.EventBus.RaiseLocalEvent(atm, new BankAtmEjectMessage { Actor = SPlayer });
            SEntMan.System<ItemSlotsSystem>().TryInsert(atm, BankAtmComponent.CardSlotId, actorCard, SPlayer);

            Authorize(atm, originalPin, SPlayer);
            Transact(atm, 1008, BankOperation.Withdraw, 50, SPlayer);
            Assert.That(_actorAccount.Balance, Is.EqualTo(500),
                "the old PIN must stop working after a PIN change");

            Authorize(atm, newPin, SPlayer);
            Transact(atm, 1009, BankOperation.Withdraw, 50, SPlayer);
            Assert.That(_actorAccount.Balance, Is.EqualTo(450),
                "the new PIN must authorize the account");
        });
    }

    [Test]
    public async Task AtmInvalidPinChangeIsRejected()
    {
        await SetupActorAccount();
        var originalPin = _actorAccount.Pin;
        var actorCard = await SpawnActorCard();
        var atm = await SpawnAtmAndCard(actorCard);

        await Server.WaitPost(() =>
        {
            Authorize(atm, originalPin, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(atm,
                new BankAtmChangePinMessage("12") { Actor = SPlayer });

            Assert.That(_actorAccount.Pin, Is.EqualTo(originalPin),
                "an invalid PIN must not change the account");
        });
    }

    private async Task<EntityUid> SpawnActorCard()
    {
        EntityUid card = default;
        await Server.WaitPost(() =>
        {
            card = SEntMan.SpawnEntity("PassengerIDCard", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = _actorAccount.AccountId;
        });
        await RunTicks(1);
        return card;
    }
}
