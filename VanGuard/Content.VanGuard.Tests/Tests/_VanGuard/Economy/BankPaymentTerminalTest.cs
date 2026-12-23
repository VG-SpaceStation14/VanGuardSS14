#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VanGuard.Economy.Components;
using Content.Server._VanGuard.Economy.Systems;
using Content.Shared._VanGuard.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Research.Prototypes;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.Economy;

/// <summary>
///     Regression tests for the restored payment terminal. The merchant locks a
///     receiving account and amount with their own card; a customer then pays by
///     using their own card on the terminal.
/// </summary>
[TestFixture]
public sealed class BankPaymentTerminalTest : InteractionTest
{
    private EntityUid _actorMind;
    private EconomyAccountComponent _actorAccount = default!;

    private async Task SetupActorAccount()
    {
        await Server.WaitPost(() =>
        {
            var bank = SEntMan.System<EconomyBankSystem>();
            var mind = SEntMan.System<SharedMindSystem>().CreateMind(ClientSession.UserId, "Actor");
            _actorMind = mind.Owner;
            SEntMan.System<SharedMindSystem>().SetUserId(mind.Owner, ClientSession.UserId, mind.Comp);
            SEntMan.System<SharedMindSystem>().TransferTo(mind, SPlayer, mind: mind);
            _actorAccount = bank.EnsureAccount(_actorMind, mind.Comp);
            bank.Deposit((_actorMind, _actorAccount), 500, "test-funding");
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
            bank.Deposit((mindUid, account), balance, "test-funding");

            card = SEntMan.SpawnEntity("PassengerIDCard", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = account.AccountId;
        });
        await RunTicks(2);
        return (mindUid, account, card);
    }

    private async Task<EntityUid> SpawnTerminal()
    {
        EntityUid terminal = default;
        await Server.WaitPost(() =>
        {
            terminal = SEntMan.SpawnEntity("BankPaymentTerminal", SEntMan.GetCoordinates(TargetCoords));
        });
        await RunTicks(2);
        return terminal;
    }

    private async Task HoldCard(EntityUid card, EntityUid? previousCard = null)
    {
        await Server.WaitPost(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            if (previousCard is { } previous && hands.IsHolding(SPlayer, previous, out _))
                Assert.That(hands.TryDrop(SPlayer, previous), Is.True);
            Assert.That(hands.TryPickupAnyHand(SPlayer, card), Is.True);
        });
        await RunTicks(1);
    }

    private void LockTerminal(EntityUid terminal, int amount)
    {
        SEntMan.EventBus.RaiseLocalEvent(terminal,
            new BankPaymentTerminalLockMessage(amount) { Actor = SPlayer });
    }

    private void Pay(EntityUid terminal, EntityUid card)
    {
        SEntMan.EventBus.RaiseLocalEvent(terminal,
            new InteractUsingEvent(SPlayer, card, terminal,
                SEntMan.GetComponent<TransformComponent>(terminal).Coordinates));
    }

    [Test]
    public async Task TerminalLockAndPaymentUseCardAccounts()
    {
        await SetupActorAccount();
        var (_, merchant, merchantCard) = await CreateAccountWithCard(100, "Merchant");
        var (_, payer, payerCard) = await CreateAccountWithCard(1000, "Payer");
        var terminal = await SpawnTerminal();

        await HoldCard(merchantCard);
        await Server.WaitPost(() =>
        {
            LockTerminal(terminal, 75);
            var component = SEntMan.GetComponent<BankPaymentTerminalComponent>(terminal);
            Assert.That(component.LockedAccountId, Is.EqualTo(merchant.AccountId));
            Assert.That(component.Amount, Is.EqualTo(75));
        });

        await HoldCard(payerCard, merchantCard);
        await Server.WaitPost(() =>
        {
            Pay(terminal, payerCard);

            Assert.That(payer.Balance, Is.EqualTo(925),
                "the paying card's account must be charged");
            Assert.That(merchant.Balance, Is.EqualTo(175),
                "the locked receiving account must be credited");
            Assert.That(_actorAccount.Balance, Is.EqualTo(500),
                "the acting player's mind account must not be involved");

            Assert.That(payer.History[^1].Reason, Is.EqualTo("payment-terminal-out"));
            Assert.That(merchant.History[^1].Reason, Is.EqualTo("payment-terminal-in"));
        });
    }

    [Test]
    public async Task TerminalUnlockRequiresTheLockingCard()
    {
        await SetupActorAccount();
        var (_, merchant, merchantCard) = await CreateAccountWithCard(100, "Merchant");
        var (_, other, otherCard) = await CreateAccountWithCard(100, "Other");
        var terminal = await SpawnTerminal();

        await HoldCard(merchantCard);
        await Server.WaitPost(() =>
        {
            LockTerminal(terminal, 50);
            var component = SEntMan.GetComponent<BankPaymentTerminalComponent>(terminal);
            Assert.That(component.LockedAccountId, Is.EqualTo(merchant.AccountId));
        });

        await HoldCard(otherCard, merchantCard);
        await Server.WaitPost(() =>
        {
            LockTerminal(terminal, 0);
            var component = SEntMan.GetComponent<BankPaymentTerminalComponent>(terminal);
            Assert.That(component.LockedAccountId, Is.EqualTo(merchant.AccountId),
                "a different card must not replace or unlock the merchant lock");
            Assert.That(other.Balance, Is.EqualTo(100));
        });

        await HoldCard(merchantCard, otherCard);
        await Server.WaitPost(() =>
        {
            LockTerminal(terminal, 0);
            var component = SEntMan.GetComponent<BankPaymentTerminalComponent>(terminal);
            Assert.That(component.LockedAccountId, Is.Null);
            Assert.That(component.Amount, Is.Zero);
        });
    }

    [Test]
    public async Task TerminalRejectsPaymentWithoutALockOrFromTheSameAccount()
    {
        await SetupActorAccount();
        var (_, merchant, merchantCard) = await CreateAccountWithCard(100, "Merchant");
        var (_, payer, payerCard) = await CreateAccountWithCard(1000, "Payer");
        var terminal = await SpawnTerminal();

        await HoldCard(payerCard);
        await Server.WaitPost(() =>
        {
            Pay(terminal, payerCard);
            Assert.That(payer.Balance, Is.EqualTo(1000));
            Assert.That(merchant.Balance, Is.EqualTo(100));
        });

        await HoldCard(merchantCard, payerCard);
        await Server.WaitPost(() =>
        {
            LockTerminal(terminal, 75);
            Pay(terminal, merchantCard);
            Assert.That(merchant.Balance, Is.EqualTo(100),
                "a card must not pay its own account");
            Assert.That(payer.Balance, Is.EqualTo(1000));
        });
    }
    [Test]
    public async Task PaymentTerminalIsRestoredAndCraftable()
    {
        EntityUid terminal = default;
        await Server.WaitPost(() =>
        {
            terminal = SEntMan.SpawnEntity("BankPaymentTerminal", SEntMan.GetCoordinates(TargetCoords));
        });
        await RunTicks(2);

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.HasComponent<BankPaymentTerminalComponent>(terminal), Is.True);
            Assert.That(SEntMan.System<UserInterfaceSystem>().HasUi(terminal, BankPaymentTerminalUiKey.Key), Is.True);
            Assert.That(SProtoMan.HasIndex<LatheRecipePrototype>(new ProtoId<LatheRecipePrototype>("BankPaymentTerminal")), Is.True,
                "the restored terminal must remain available from the service lathe");
        });
    }

}
