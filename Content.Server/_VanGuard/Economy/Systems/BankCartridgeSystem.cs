using Content.Server._VanGuard.Economy.Components;
using Content.Server.Station.Systems;
using Content.Shared._VanGuard.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.PDA;
using Content.Shared.Roles.Jobs;
using Content.Shared.Station.Components;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Economy.Systems;

public sealed partial class BankCartridgeSystem : EntitySystem
{
    private const int MaxSearchQueryLength = 64;
    private const int MaxSearchResults = 20;

    private static readonly TimeSpan SearchCooldown = TimeSpan.FromMilliseconds(250);

    [Dependency] private EconomyBankSystem _bank = default!;
    [Dependency] private EconomyBankTransactionSystem _transactions = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private CartridgeLoaderSystem _loader = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BankCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
        SubscribeLocalEvent<BankCartridgeComponent, CartridgeAddedEvent>(OnCartridgeAdded);
        SubscribeLocalEvent<BankCartridgeComponent, CartridgeRemovedEvent>(OnCartridgeRemoved);
        SubscribeLocalEvent<BankCartridgeComponent, CartridgeDeactivatedEvent>(OnDeactivated);
        SubscribeLocalEvent<BankCartridgeComponent, CartridgeMessageEvent>(OnMessage);
        SubscribeLocalEvent<BankAccountChangedEvent>(OnAccountChanged);
        SubscribeLocalEvent<EntInsertedIntoContainerMessage>(OnPdaCardChanged);
        SubscribeLocalEvent<EntRemovedFromContainerMessage>(OnPdaCardChanged);
        SubscribeLocalEvent<CartridgeLoaderComponent, BoundUIClosedEvent>(OnLoaderUiClosed);
    }

    private void OnUiReady(Entity<BankCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        // Bind the view to the player who actually opened the PDA. The account
        // is resolved from the card inside that PDA, never from the viewer.
        ent.Comp.LoaderUid = args.Loader.Owner;
        ent.Comp.ViewerUid = args.Actor;
        ClearAuthorization(ent.Comp);
        ResetTransferState(ent.Comp);
        ent.Comp.LastAuthStatus = BankTransactionStatus.InvalidRequest;
        SendState(ent, args.Actor);
    }

    private void OnCartridgeAdded(Entity<BankCartridgeComponent> ent, ref CartridgeAddedEvent args)
    {
        ent.Comp.LoaderUid = args.Loader;
        ClearAuthorization(ent.Comp);
    }

    private void OnCartridgeRemoved(Entity<BankCartridgeComponent> ent, ref CartridgeRemovedEvent args)
    {
        ent.Comp.LoaderUid = null;
        ent.Comp.ViewerUid = null;
        ClearAuthorization(ent.Comp);
        ResetTransferState(ent.Comp);
    }

    private void OnDeactivated(Entity<BankCartridgeComponent> ent, ref CartridgeDeactivatedEvent args)
    {
        ClearAuthorization(ent.Comp);
        ResetTransferState(ent.Comp);
    }

    private void OnLoaderUiClosed(Entity<CartridgeLoaderComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!args.UiKey.Equals(ent.Comp.UiKey))
            return;

        if (ent.Comp.ActiveProgram is not { } program
            || !TryComp<BankCartridgeComponent>(program, out var cartridge))
        {
            return;
        }

        ClearAuthorization(cartridge);
        cartridge.ViewerUid = null;
        ResetTransferState(cartridge);
    }

    private void OnPdaCardChanged(EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == PdaComponent.PdaIdSlotId)
            InvalidateLoader(args.Container.Owner);
    }

    private void OnPdaCardChanged(EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == PdaComponent.PdaIdSlotId)
            InvalidateLoader(args.Container.Owner);
    }

    private void InvalidateLoader(EntityUid loader)
    {
        if (!Exists(loader))
            return;

        var query = EntityQueryEnumerator<BankCartridgeComponent>();
        while (query.MoveNext(out var uid, out var cartridge))
        {
            if (cartridge.LoaderUid != loader || !Exists(uid))
                continue;

            ClearAuthorization(cartridge);
            ResetTransferState(cartridge);
            cartridge.LastAuthStatus = BankTransactionStatus.NotAuthorized;

            if (cartridge.ViewerUid is { } viewer)
                SendState((uid, cartridge), viewer, loader);
        }
    }

    private void OnMessage(Entity<BankCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        if (args.Actor is not { Valid: true } actor || ent.Comp.ViewerUid != actor)
            return;

        switch (args)
        {
            case BankCartridgeAuthMessage auth:
                HandleAuth(ent, actor, auth.Pin);
                break;
            case BankCartridgeSearchMessage search:
                if (!TryGetAuthorizedAccount(ent, out _, out var searchAccount))
                {
                    DenyUnauthorized(ent, actor);
                    return;
                }
                HandleSearch(ent, actor, searchAccount, search.Query);
                break;
            case BankCartridgeTransferMessage transfer:
                if (!TryGetAuthorizedAccount(ent, out _, out var transferAccount))
                {
                    DenyUnauthorized(ent, actor);
                    return;
                }
                HandleTransfer(ent, actor, transferAccount, transfer);
                break;
            default:
                return;
        }

        if (TryGetAuthorizedAccount(ent, out _, out _))
            ent.Comp.LastAuthStatus = BankTransactionStatus.InvalidRequest;

        SendState(ent, actor);
    }

    private void HandleAuth(Entity<BankCartridgeComponent> ent, EntityUid actor, string pin)
    {
        Entity<IdCardComponent> card = default;
        Entity<EconomyAccountComponent> account = default;
        if (ent.Comp.LoaderUid is not { } loader
            || !_bank.TryGetLoaderAccount(loader, out card, out account))
        {
            ClearAuthorization(ent.Comp);
            ResetTransferState(ent.Comp);
            ent.Comp.LastAuthStatus = card.Owner == EntityUid.Invalid
                ? BankTransactionStatus.NoCard
                : BankTransactionStatus.NoAccount;
            return;
        }

        if (!_bank.VerifyPin(account, pin))
        {
            ClearAuthorization(ent.Comp);
            ResetTransferState(ent.Comp);
            ent.Comp.LastAuthStatus = BankTransactionStatus.WrongPin;
            return;
        }

        ent.Comp.AuthorizedCardUid = card.Owner;
        ent.Comp.AuthorizedAccountId = account.Comp.AccountId;
        ent.Comp.LastAuthStatus = BankTransactionStatus.InvalidRequest;
        ResetTransferState(ent.Comp);
    }

    private void DenyUnauthorized(Entity<BankCartridgeComponent> ent, EntityUid actor)
    {
        ClearAuthorization(ent.Comp);
        ResetTransferState(ent.Comp);
        ent.Comp.LastAuthStatus = BankTransactionStatus.NotAuthorized;
        SendState(ent, actor);
    }

    private void HandleSearch(
        Entity<BankCartridgeComponent> ent,
        EntityUid actor,
        Entity<EconomyAccountComponent> senderAccount,
        string query)
    {
        query = (query ?? string.Empty).Trim();
        var now = _timing.CurTime;
        if (now < ent.Comp.NextSearchTime)
        {
            ent.Comp.TransferSearchStatus = BankTransferSearchStatus.RateLimited;
            ent.Comp.TransferQuery = query;
            ent.Comp.TransferResults.Clear();
            return;
        }

        ent.Comp.NextSearchTime = now + SearchCooldown;
        var result = SearchRecipients(actor, senderAccount, query);
        ent.Comp.TransferSearchStatus = result.Status;
        ent.Comp.TransferQuery = result.Query;
        ent.Comp.TransferResults = result.Recipients;
    }

    private void HandleTransfer(
        Entity<BankCartridgeComponent> ent,
        EntityUid actor,
        Entity<EconomyAccountComponent> senderAccount,
        BankCartridgeTransferMessage message)
    {
        var status = _transactions.Transfer(
            actor,
            senderAccount,
            message.Recipient,
            message.Amount,
            message.RequestId,
            out var result);

        ent.Comp.LastTransferStatus = status;
        ent.Comp.LastTransferRequestId = message.RequestId;
        ent.Comp.LastTransferAmount = message.Amount;

        if (status == BankTransferStatus.Success && result.RecipientBody is { } recipientBody)
            NotifyRecipient(recipientBody, result.SenderName, result.Amount);
    }

    /// <summary>
    ///     Convenience overload for a player presenting an ID card. It resolves
    ///     the sender account from that card, never from the actor's mind.
    /// </summary>
    public BankRecipientSearchResult SearchRecipients(EntityUid actor, string query)
    {
        if (!_bank.TryGetPresentedAccount(actor, out _, out var senderAccount))
        {
            query = (query ?? string.Empty).Trim();
            return new BankRecipientSearchResult(BankTransferSearchStatus.NoAccount, query, new());
        }

        return SearchRecipients(actor, senderAccount, query);
    }

    /// <summary>
    ///     Searches only characters that are currently on the actor's station
    ///     and have a valid personal account. The sender account is used only to
    ///     exclude the account the card is charging; any other character,
    ///     including the actor's own account, stays a valid recipient. No
    ///     balances, PINs, full account numbers or account ids are returned.
    /// </summary>
    public BankRecipientSearchResult SearchRecipients(
        EntityUid actor,
        Entity<EconomyAccountComponent> senderAccount,
        string query)
    {
        query = (query ?? string.Empty).Trim();
        if (query.Length > MaxSearchQueryLength)
            return new BankRecipientSearchResult(BankTransferSearchStatus.InvalidQuery, query, new());

        if (query.Length == 0)
            return new BankRecipientSearchResult(BankTransferSearchStatus.EmptyQuery, query, new());

        if (!EconomyBankSystem.IsValidAccountId(senderAccount.Comp.AccountId))
            return new BankRecipientSearchResult(BankTransferSearchStatus.NoAccount, query, new());

        if (!Exists(actor))
            return new BankRecipientSearchResult(BankTransferSearchStatus.NoAccount, query, new());

        var station = GetStation(actor);
        if (station == null)
        {
            Log.Info($"Bank search '{query}' by {ToPrettyString(actor)}: actor has no station.");
            return new BankRecipientSearchResult(BankTransferSearchStatus.NoAccount, query, new());
        }

        var results = new List<BankTransferRecipient>();
        var seenAccounts = new HashSet<string>(StringComparer.Ordinal);
        var scanned = 0;
        var skippedSender = 0;
        var skippedInvalid = 0;
        var skippedNpc = 0;
        var skippedBody = 0;
        var skippedStation = 0;
        var skippedName = 0;
        var skippedDuplicate = 0;

        var accountQuery = EntityQueryEnumerator<EconomyAccountComponent, MindComponent>();
        while (accountQuery.MoveNext(out var mindUid, out var account, out var mind))
        {
            scanned++;

            if (!EconomyBankSystem.IsValidAccountId(account.AccountId))
            {
                skippedInvalid++;
                continue;
            }

            if (string.Equals(account.AccountId, senderAccount.Comp.AccountId, StringComparison.Ordinal))
            {
                skippedSender++;
                continue;
            }

            // Player-origin minds remain searchable even if their current
            // UserId is temporarily absent (SSD/admin possession). NPC/service
            // minds created without a user have no OriginalOwnerUserId.
            if (mind.UserId == null && mind.OriginalOwnerUserId == null)
            {
                skippedNpc++;
                continue;
            }

            if (mind.OwnedEntity is not { } body
                || !Exists(body)
                || !TryComp<MindContainerComponent>(body, out var container)
                || container.Mind != mindUid)
            {
                skippedBody++;
                continue;
            }

            if (HasComp<GhostComponent>(body))
            {
                skippedNpc++;
                continue;
            }

            if (GetStation(body) != station)
            {
                skippedStation++;
                continue;
            }

            var name = !string.IsNullOrWhiteSpace(mind.CharacterName)
                ? mind.CharacterName!
                : account.OwnerName;
            if (string.IsNullOrWhiteSpace(name))
                name = Name(body);
            if (string.IsNullOrWhiteSpace(name)
                || !name.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                skippedName++;
                continue;
            }

            if (!seenAccounts.Add(account.AccountId))
            {
                skippedDuplicate++;
                continue;
            }

            string? jobTitle = null;
            if (_jobs.MindTryGetJob(mindUid, out var job))
            {
                jobTitle = job.LocalizedName;
            }
            else if (_idCard.TryFindIdCard(body, out var idCard)
                && !string.IsNullOrWhiteSpace(idCard.Value.Comp.LocalizedJobTitle))
            {
                jobTitle = idCard.Value.Comp.LocalizedJobTitle;
            }

            results.Add(new BankTransferRecipient(
                GetNetEntity(mindUid),
                name,
                jobTitle,
                BankAccountFormat.Mask(account.AccountId)));
        }

        results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        if (results.Count > MaxSearchResults)
            results.RemoveRange(MaxSearchResults, results.Count - MaxSearchResults);

        // One line per search is enough to diagnose a real-game mismatch without
        // spamming the log for every candidate or every frame. Successful
        // searches stay at debug level; an empty result is the case worth
        // surfacing.
        var summary = $"Bank search '{query}' by {ToPrettyString(actor)}: station={station}, scanned={scanned}, "
                      + $"sender={skippedSender}, invalidAccount={skippedInvalid}, npc={skippedNpc}, "
                      + $"body={skippedBody}, stationMismatch={skippedStation}, name={skippedName}, "
                      + $"duplicate={skippedDuplicate}, results={results.Count}.";

        if (results.Count == 0)
            Log.Info(summary);
        else
            Log.Debug(summary);

        return new BankRecipientSearchResult(
            results.Count == 0 ? BankTransferSearchStatus.NoResults : BankTransferSearchStatus.Results,
            query,
            results);
    }

    /// <summary>
    ///     Resolves the station from the body. A StationTracker can deliberately
    ///     tether an entity to a station without a grid, but a player body with an
    ///     unset tracker must still fall back to its current station grid.
    /// </summary>
    private EntityUid? GetStation(EntityUid body)
    {
        if (_station.GetOwningStation(body) is { } station)
            return station;

        var xform = Transform(body);
        if (xform.GridUid is not { } grid)
            return null;

        if (TryComp<StationMemberComponent>(grid, out var member))
            return member.Station;

        // Some admin-loaded or remapped grids can have station data without
        // the usual StationMember component. Keep the same station boundary;
        // never fall back to "any grid".
        foreach (var stationEntity in _station.GetStations())
        {
            var stationCandidate = new Entity<StationDataComponent?>(stationEntity.Owner, stationEntity.Comp);
            if (_station.GetLargestGrid(stationCandidate) == grid)
                return stationEntity.Owner;
        }

        return null;
    }

    private void NotifyRecipient(EntityUid recipientBody, string? senderName, int amount)
    {
        if (!_idCard.TryFindIdCard(recipientBody, out var idCard))
            return;

        var cardUid = idCard.Value.Owner;
        var pdaQuery = EntityQueryEnumerator<PdaComponent, CartridgeLoaderComponent>();
        while (pdaQuery.MoveNext(out var pdaUid, out var pda, out var loader))
        {
            if (pda.ContainedId != cardUid && pda.PdaOwner != cardUid)
                continue;

            var sender = string.IsNullOrWhiteSpace(senderName)
                ? Loc.GetString("generic-unknown-title")
                : senderName;

            _loader.SendNotification(
                pdaUid,
                Loc.GetString("bank-transfer-notification-title"),
                Loc.GetString("bank-transfer-notification-body",
                    ("amount", amount.ToString()),
                    ("sender", sender)),
                loader);
            return;
        }
    }

    private void OnAccountChanged(ref BankAccountChangedEvent args)
    {
        var query = EntityQueryEnumerator<BankCartridgeComponent>();
        while (query.MoveNext(out var cartridgeUid, out var cartridge))
        {
            if (cartridge.LoaderUid is not { } loader || cartridge.ViewerUid is not { } viewer)
                continue;

            if (!TryGetAuthorizedAccount((cartridgeUid, cartridge), out _, out var account)
                || account.Owner != args.AccountOwner)
            {
                continue;
            }

            SendState((cartridgeUid, cartridge), viewer, loader);
        }
    }

    private bool TryGetAuthorizedAccount(
        Entity<BankCartridgeComponent> ent,
        out Entity<IdCardComponent> card,
        out Entity<EconomyAccountComponent> account)
    {
        card = default;
        account = default;

        if (ent.Comp.LoaderUid is not { } loader
            || ent.Comp.AuthorizedCardUid is not { } authorizedCard
            || ent.Comp.AuthorizedAccountId is not { } authorizedAccountId)
        {
            return false;
        }

        if (!_bank.TryGetLoaderAccount(loader, out card, out account))
            return false;

        if (card.Owner != authorizedCard)
            return false;

        return string.Equals(account.Comp.AccountId, authorizedAccountId, StringComparison.Ordinal);
    }

    private void SendState(Entity<BankCartridgeComponent> ent, EntityUid viewer, EntityUid? loader = null)
    {
        loader ??= ent.Comp.LoaderUid;
        if (loader is not { } loaderUid || !Exists(loaderUid))
            return;

        Entity<IdCardComponent> card = default;
        Entity<EconomyAccountComponent> account = default;
        var hasAccount = false;

        if (_bank.TryGetLoaderAccount(loaderUid, out card, out account))
            hasAccount = true;

        var hasCard = card.Owner != EntityUid.Invalid;
        var cardOwnerName = hasCard ? card.Comp.FullName ?? string.Empty : string.Empty;

        var authorized = hasAccount
            && TryGetAuthorizedAccount(ent, out _, out _);

        BankAccountUiState accountState;
        if (authorized)
        {
            accountState = _transactions.BuildState(
                account,
                authorized: true,
                hasCard: hasCard,
                cardOwnerName: cardOwnerName);
        }
        else
        {
            var status = ent.Comp.LastAuthStatus;
            if (!hasCard)
                status = BankTransactionStatus.NoCard;
            else if (!hasAccount)
                status = BankTransactionStatus.NoAccount;
            else if (status == BankTransactionStatus.Success)
                status = BankTransactionStatus.NotAuthorized;

            accountState = new BankAccountUiState(
                null,
                string.Empty,
                0,
                null,
                status,
                hasCard: hasCard,
                authorized: false,
                cardOwnerName: cardOwnerName);
        }

        var transferState = new BankTransferUiState(
            ent.Comp.TransferSearchStatus,
            ent.Comp.TransferQuery,
            ent.Comp.TransferResults,
            ent.Comp.LastTransferStatus,
            ent.Comp.LastTransferRequestId,
            ent.Comp.LastTransferAmount);

        _loader.UpdateCartridgeUiState(loaderUid, new BankCartridgeUiState(accountState, transferState));
    }

    private static void ClearAuthorization(BankCartridgeComponent component)
    {
        component.AuthorizedCardUid = null;
        component.AuthorizedAccountId = null;
    }

    private static void ResetTransferState(BankCartridgeComponent component)
    {
        component.TransferQuery = string.Empty;
        component.TransferResults.Clear();
        component.TransferSearchStatus = BankTransferSearchStatus.Idle;
        component.LastTransferStatus = BankTransferStatus.None;
        component.LastTransferRequestId = 0;
        component.LastTransferAmount = 0;
        component.NextSearchTime = default;
    }
}

public readonly record struct BankRecipientSearchResult(
    BankTransferSearchStatus Status,
    string Query,
    List<BankTransferRecipient> Recipients);
