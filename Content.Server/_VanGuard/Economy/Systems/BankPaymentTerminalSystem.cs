using Content.Server._VanGuard.Economy.Components;
using Content.Shared._VanGuard.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._VanGuard.Economy.Systems;

/// <summary>
///     Restores the old payment terminal flow on top of the unified bank model.
///     The merchant locks a receiving account and amount by presenting their own
///     ID card; a customer then uses any card bound to an account on the terminal
///     to pay that amount to the locked account. The card is the only source of
///     the payer account and the terminal never consults the payer's mind.
/// </summary>
public sealed partial class BankPaymentTerminalSystem : EntitySystem
{
    [Dependency] private EconomyBankSystem _bank = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private long _nextPaymentId = 1;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BankPaymentTerminalComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<BankPaymentTerminalComponent, BankPaymentTerminalLockMessage>(OnLock);
        SubscribeLocalEvent<BankPaymentTerminalComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnUiOpened(Entity<BankPaymentTerminalComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not BankPaymentTerminalUiKey)
            return;

        SendState(ent);
    }

    private void OnLock(Entity<BankPaymentTerminalComponent> ent, ref BankPaymentTerminalLockMessage args)
    {
        if (args.Actor is not { Valid: true } user)
            return;

        if (!TryGetHeldCard(user, out var cardUid)
            || !_bank.TryGetCardAccount(cardUid, out var account))
        {
            _popup.PopupEntity(Loc.GetString("bank-payment-terminal-no-card"), ent.Owner, user);
            _audio.PlayPvs(ent.Comp.DenySound, ent.Owner);
            return;
        }

        if (ent.Comp.LockedAccountId == null)
        {
            if (args.Amount <= 0 || args.Amount > BankTransactionLimits.MaxTransaction)
            {
                _popup.PopupEntity(Loc.GetString("bank-payment-terminal-invalid-amount"), ent.Owner, user);
                _audio.PlayPvs(ent.Comp.DenySound, ent.Owner);
                return;
            }

            ent.Comp.LockedAccountId = account.Comp.AccountId;
            ent.Comp.Amount = args.Amount;
            _audio.PlayPvs(ent.Comp.AcceptSound, ent.Owner);
        }
        else if (string.Equals(ent.Comp.LockedAccountId, account.Comp.AccountId, StringComparison.Ordinal))
        {
            ent.Comp.LockedAccountId = null;
            ent.Comp.Amount = 0;
            _audio.PlayPvs(ent.Comp.AcceptSound, ent.Owner);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("bank-payment-terminal-locked"), ent.Owner, user);
            _audio.PlayPvs(ent.Comp.DenySound, ent.Owner);
        }

        SendState(ent);
    }

    private void OnInteractUsing(Entity<BankPaymentTerminalComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.LockedAccountId is not { } targetAccountId || ent.Comp.Amount <= 0)
            return;

        if (!TryComp<IdCardComponent>(args.Used, out _))
            return;

        // Payment card presentation is contactless, like the historical terminal
        // and the vending machines. The physical card still determines the
        // charged account; the payer's mind is never used.
        if (!_bank.TryGetCardAccount(args.Used, out var payerAccount))
        {
            _popup.PopupEntity(Loc.GetString("bank-payment-terminal-no-card"), ent.Owner, args.User);
            _audio.PlayPvs(ent.Comp.DenySound, ent.Owner);
            args.Handled = true;
            return;
        }

        if (!_bank.TryFindAccountById(targetAccountId, out var targetAccount))
        {
            _popup.PopupEntity(Loc.GetString("bank-payment-terminal-invalid-target"), ent.Owner, args.User);
            _audio.PlayPvs(ent.Comp.DenySound, ent.Owner);
            args.Handled = true;
            return;
        }

        if (string.Equals(payerAccount.Comp.AccountId, targetAccount.Comp.AccountId, StringComparison.Ordinal))
        {
            _popup.PopupEntity(Loc.GetString("bank-payment-terminal-same-account"), ent.Owner, args.User);
            _audio.PlayPvs(ent.Comp.DenySound, ent.Owner);
            args.Handled = true;
            return;
        }

        if (!_bank.TransferAtomic(
                payerAccount,
                targetAccount,
                ent.Comp.Amount,
                "payment-terminal-out",
                "payment-terminal-in",
                _nextPaymentId))
        {
            _popup.PopupEntity(Loc.GetString("bank-payment-terminal-failed"), ent.Owner, args.User);
            _audio.PlayPvs(ent.Comp.DenySound, ent.Owner);
            args.Handled = true;
            return;
        }

        _nextPaymentId++;
        _popup.PopupEntity(Loc.GetString("bank-payment-terminal-success",
            ("amount", ent.Comp.Amount)), ent.Owner, args.User);
        _audio.PlayPvs(ent.Comp.AcceptSound, ent.Owner);
        args.Handled = true;
    }

    private bool TryGetHeldCard(EntityUid user, out EntityUid card)
    {
        if (_hands.GetActiveItem(user) is { } held
            && HasComp<IdCardComponent>(held))
        {
            card = held;
            return true;
        }

        card = EntityUid.Invalid;
        return false;
    }

    private void SendState(Entity<BankPaymentTerminalComponent> ent)
    {
        var owner = string.Empty;
        if (ent.Comp.LockedAccountId is { } accountId
            && _bank.TryFindAccountById(accountId, out var account))
        {
            owner = account.Comp.OwnerName;
        }

        _ui.SetUiState(ent.Owner, BankPaymentTerminalUiKey.Key,
            new BankPaymentTerminalUiState(ent.Comp.LockedAccountId != null, ent.Comp.Amount, owner));
    }
}
