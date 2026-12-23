#nullable enable
using System.Linq;
using System.Reflection;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VanGuard.Economy.Components;
using Content.Server._VanGuard.Economy.Systems;
using Content.Server.Station.Systems;
using Content.Shared._VanGuard.Economy;
using Content.Shared._VanGuard.Mind;
using Content.Shared.Access.Components;
using Content.Shared.CartridgeLoader;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.PDA;
using Content.Shared.Station.Components;
using Robust.Shared.Network;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.Economy;

/// <summary>
///     Regression tests for the PDA bank cartridge's card-based account model
///     and PIN authorization. Authorization is bound to the card inside the PDA.
/// </summary>
[TestFixture]
public sealed class BankCartridgeAccessTest : InteractionTest
{
    private EntityUid _actorMind;
    private EconomyAccountComponent _actorAccount = default!;
    private EntityUid _station;

    private async Task SetupStationAndActor()
    {
        var stationSystem = SEntMan.System<ServerStationSystem>();
        var mindSystem = SEntMan.System<SharedMindSystem>();
        var bank = SEntMan.System<EconomyBankSystem>();

        await Server.WaitPost(() =>
        {
            _station = SEntMan.SpawnEntity(null, new EntityCoordinates(MapData.MapUid, default));
            SEntMan.AddComponent<StationDataComponent>(_station);
            stationSystem.AddGridToStation(_station, MapData.Grid);

            var mind = mindSystem.CreateMind(ClientSession.UserId, "Actor");
            _actorMind = mind.Owner;
            mindSystem.SetUserId(mind.Owner, ClientSession.UserId, mind.Comp);
            mindSystem.TransferTo(mind, SPlayer, mind: mind);
            _actorAccount = bank.EnsureAccount(_actorMind, mind.Comp);
            SetKnownPin(_actorAccount, mind.Comp, "2222");
            bank.Deposit((_actorMind, _actorAccount), 500, "test-funding");
        });
        await RunTicks(2);
    }

    private async Task<(EntityUid Mind, EconomyAccountComponent Account, EntityUid Card)> CreateVictim(
        int balance,
        string pin)
    {
        EntityUid mind = default;
        EntityUid card = default;
        EconomyAccountComponent account = default!;

        await Server.WaitPost(() =>
        {
            var bank = SEntMan.System<EconomyBankSystem>();
            var mindEnt = SEntMan.System<SharedMindSystem>().CreateMind(userId: null, name: "Victim");
            mind = mindEnt.Owner;
            account = bank.EnsureAccount(mind, mindEnt.Comp);
            SetKnownPin(account, mindEnt.Comp, pin);
            bank.Deposit((mind, account), balance, "test-funding");

            card = SEntMan.SpawnEntity("PassengerIDCard", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = account.AccountId;
        });
        await RunTicks(2);
        return (mind, account, card);
    }

    private async Task<(EntityUid Mind, EntityUid Body, EconomyAccountComponent Account)> CreateRecipient(
        int balance)
    {
        EntityUid mind = default;
        EntityUid body = default;
        EconomyAccountComponent account = default!;

        await Server.WaitPost(() =>
        {
            var bank = SEntMan.System<EconomyBankSystem>();
            var mindSystem = SEntMan.System<SharedMindSystem>();
            body = SEntMan.SpawnEntity("InteractionTestMob",
                new EntityCoordinates(MapData.Grid, new System.Numerics.Vector2(0.5f, 0.5f)));
            SEntMan.EnsureComponent<MindContainerComponent>(body);

            var mindEnt = mindSystem.CreateMind(userId: null, "Recipient");
            // The analyzer restricts this to SharedMindSystem; creating a real
            // session here is unnecessary for a transfer recipient.
            typeof(MindComponent).GetProperty("OriginalOwnerUserId")!
                .SetValue(mindEnt.Comp, new NetUserId(Guid.NewGuid()));
            mind = mindEnt.Owner;
            mindSystem.TransferTo(mindEnt, body, mind: mindEnt);
            account = bank.EnsureAccount(mind, mindEnt.Comp);
            bank.Deposit((mind, account), balance, "test-funding");
        });
        await RunTicks(2);
        return (mind, body, account);
    }

    private async Task<(EntityUid Pda, EntityUid Cartridge)> SpawnPdaWithCard(string? accountId, bool removeCard = false)
    {
        EntityUid pda = default;
        EntityUid cartridge = default;

        await Server.WaitPost(() =>
        {
            pda = SEntMan.SpawnEntity("PassengerPDA", SEntMan.GetCoordinates(TargetCoords));
        });
        await RunTicks(2);

        await Server.WaitPost(() =>
        {
            var pdaComp = SEntMan.GetComponent<PdaComponent>(pda);
            Assert.That(pdaComp.ContainedId, Is.Not.Null);
            if (removeCard)
                SEntMan.System<ItemSlotsSystem>().TryEject(pda, PdaComponent.PdaIdSlotId, SPlayer, out _);
            else if (accountId != null)
                SEntMan.GetComponent<IdCardComponent>(pdaComp.ContainedId!.Value).BankAccountId = accountId;

            var loader = SEntMan.GetComponent<CartridgeLoaderComponent>(pda);
            var loaderSystem = SEntMan.System<CartridgeLoaderSystem>();
            cartridge = loaderSystem.GetAllPrograms(pda)
                .Single(uid => SEntMan.HasComponent<BankCartridgeComponent>(uid));
            loaderSystem.ActivateProgram((pda, loader), cartridge);

            var ready = new CartridgeUiReadyEvent((pda, loader), SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(cartridge, ref ready);
        });
        await RunTicks(2);
        return (pda, cartridge);
    }

    private async Task<EntityUid> CreateCardForAccount(string accountId)
    {
        EntityUid card = default;
        await Server.WaitPost(() =>
        {
            card = SEntMan.SpawnEntity("PassengerIDCard", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.GetComponent<IdCardComponent>(card).BankAccountId = accountId;
        });
        await RunTicks(1);
        return card;
    }

    private void SendAuth(EntityUid pda, EntityUid cartridge, string pin)
    {
        CartridgeMessageEvent auth = new BankCartridgeAuthMessage(pin)
        {
            Actor = SPlayer,
            LoaderUid = SEntMan.GetNetEntity(pda),
        };
        SEntMan.EventBus.RaiseLocalEvent(cartridge, auth);
    }

    private void SendTransfer(EntityUid pda, EntityUid cartridge, NetEntity recipient, int amount, int requestId)
    {
        CartridgeMessageEvent transfer = new BankCartridgeTransferMessage(recipient, amount, requestId)
        {
            Actor = SPlayer,
            LoaderUid = SEntMan.GetNetEntity(pda),
        };
        SEntMan.EventBus.RaiseLocalEvent(cartridge, transfer);
    }

    [Test]
    public async Task CartridgeUsesPdaCardAccountAndPin()
    {
        await SetupStationAndActor();
        var (_, victim, _) = await CreateVictim(700, "1357");
        var (pda, cartridge) = await SpawnPdaWithCard(victim.AccountId);

        await Server.WaitPost(() =>
        {
            SendAuth(pda, cartridge, _actorAccount.Pin);
            var component = SEntMan.GetComponent<BankCartridgeComponent>(cartridge);
            Assert.That(component.AuthorizedAccountId, Is.Null,
                "the actor's own PIN must not unlock a card bound to another account");

            SendAuth(pda, cartridge, "1357");
            Assert.That(component.AuthorizedAccountId, Is.EqualTo(victim.AccountId),
                "the PDA card's account must be authorized by its own PIN");
        });
    }

    [Test]
    public async Task CartridgeRejectsForeignCardWithWrongPin()
    {
        await SetupStationAndActor();
        var (_, victim, _) = await CreateVictim(700, "1357");
        var (pda, cartridge) = await SpawnPdaWithCard(victim.AccountId);

        await Server.WaitPost(() =>
        {
            SendAuth(pda, cartridge, "0000");
            var component = SEntMan.GetComponent<BankCartridgeComponent>(cartridge);
            Assert.That(component.AuthorizedAccountId, Is.Null);
            Assert.That(victim.Balance, Is.EqualTo(700));
            Assert.That(_actorAccount.Balance, Is.EqualTo(500));
        });
    }

    [Test]
    public async Task CartridgeWithoutCardDoesNotFallBackToMindAccount()
    {
        await SetupStationAndActor();
        var (pda, cartridge) = await SpawnPdaWithCard(accountId: null, removeCard: true);

        await Server.WaitPost(() =>
        {
            SendAuth(pda, cartridge, _actorAccount.Pin);
            var component = SEntMan.GetComponent<BankCartridgeComponent>(cartridge);
            Assert.That(component.AuthorizedAccountId, Is.Null,
                "an empty PDA must never fall back to the actor's mind account");
            Assert.That(_actorAccount.Balance, Is.EqualTo(500));
        });
    }

    [Test]
    public async Task CartridgeTransferChargesTheCardsAccount()
    {
        await SetupStationAndActor();
        var (_, victim, _) = await CreateVictim(700, "1357");
        var (recipientMind, _, recipientAccount) = await CreateRecipient(100);
        var (pda, cartridge) = await SpawnPdaWithCard(victim.AccountId);

        await Server.WaitPost(() =>
        {
            SendAuth(pda, cartridge, "1357");
            SendTransfer(pda, cartridge, SEntMan.GetNetEntity(recipientMind), 150, 2001);

            Assert.That(victim.Balance, Is.EqualTo(550),
                "the transfer must be paid from the PDA card's account");
            Assert.That(recipientAccount.Balance, Is.EqualTo(250));
            Assert.That(_actorAccount.Balance, Is.EqualTo(500),
                "the actor's own account must not be used as the sender");
        });
    }

    [Test]
    public async Task CartridgeCardRemovalInvalidatesTheSession()
    {
        await SetupStationAndActor();
        var (_, victim, _) = await CreateVictim(700, "1357");
        var (recipientMind, _, recipientAccount) = await CreateRecipient(100);
        var (pda, cartridge) = await SpawnPdaWithCard(victim.AccountId);

        await Server.WaitPost(() =>
        {
            SendAuth(pda, cartridge, "1357");
            Assert.That(SEntMan.GetComponent<BankCartridgeComponent>(cartridge).AuthorizedAccountId,
                Is.EqualTo(victim.AccountId));

            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(
                pda, PdaComponent.PdaIdSlotId, SPlayer, out _), Is.True);
        });
        await RunTicks(2);

        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<BankCartridgeComponent>(cartridge);
            Assert.That(component.AuthorizedAccountId, Is.Null,
                "removing the card must clear the authorization");

            SendTransfer(pda, cartridge, SEntMan.GetNetEntity(recipientMind), 150, 2002);
            Assert.That(victim.Balance, Is.EqualTo(700));
            Assert.That(recipientAccount.Balance, Is.EqualTo(100));
            Assert.That(_actorAccount.Balance, Is.EqualTo(500));
        });
    }

    [Test]
    public async Task CartridgeCardSwapInvalidatesTheSession()
    {
        await SetupStationAndActor();
        var (_, victim, _) = await CreateVictim(700, "1357");
        var (recipientMind, _, recipientAccount) = await CreateRecipient(100);
        var actorCard = await CreateCardForAccount(_actorAccount.AccountId);
        var (pda, cartridge) = await SpawnPdaWithCard(victim.AccountId);

        await Server.WaitPost(() =>
        {
            SendAuth(pda, cartridge, "1357");
            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(pda, PdaComponent.PdaIdSlotId, SPlayer, out _), Is.True);
            Assert.That(slots.TryInsert(pda, PdaComponent.PdaIdSlotId, actorCard, SPlayer), Is.True);
        });
        await RunTicks(2);

        await Server.WaitPost(() =>
        {
            SendTransfer(pda, cartridge, SEntMan.GetNetEntity(recipientMind), 150, 2003);

            Assert.That(victim.Balance, Is.EqualTo(700));
            Assert.That(recipientAccount.Balance, Is.EqualTo(100));
            Assert.That(_actorAccount.Balance, Is.EqualTo(500),
                "the actor's card must not inherit the victim card's authorization");
        });
    }
    private static void SetKnownPin(EconomyAccountComponent account, MindComponent mind, string pin)
    {
        // Tests fix deterministic PINs. Keep the character memory in sync with
        // the account, which remains the source of truth.
        account.Pin = pin;
        mind.AddMemory(new Memory("character-info-memory-pin", pin));
    }

}
