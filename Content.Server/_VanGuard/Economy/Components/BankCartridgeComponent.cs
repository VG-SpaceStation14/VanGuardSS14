using Content.Shared._VanGuard.Economy;
using Robust.Shared.GameStates;

namespace Content.Server._VanGuard.Economy.Components;

/// <summary>
///     Marks a PDA cartridge as the bank application. The account is resolved
///     from the physical ID card inserted in the PDA and unlocked with that
///     account's PIN; the cartridge stores no balance.
/// </summary>
[RegisterComponent]
public sealed partial class BankCartridgeComponent : Component
{
    [ViewVariables]
    public EntityUid? LoaderUid;

    [ViewVariables]
    public EntityUid? ViewerUid;

    /// <summary>
    ///     The physical ID card whose PIN unlocked this cartridge session.
    /// </summary>
    [ViewVariables]
    public EntityUid? AuthorizedCardUid;

    /// <summary>
    ///     The account id resolved from <see cref="AuthorizedCardUid"/> when the
    ///     session was authorized. The session is invalidated whenever the card
    ///     or its bank binding changes.
    /// </summary>
    [ViewVariables]
    public string? AuthorizedAccountId;

    /// <summary>
    ///     Status to show while the cartridge is not authorized.
    /// </summary>
    [ViewVariables]
    public BankTransactionStatus LastAuthStatus = BankTransactionStatus.InvalidRequest;

    [ViewVariables]
    public string TransferQuery = string.Empty;

    [ViewVariables]
    public List<BankTransferRecipient> TransferResults = new();

    [ViewVariables]
    public BankTransferSearchStatus TransferSearchStatus = BankTransferSearchStatus.Idle;

    [ViewVariables]
    public BankTransferStatus LastTransferStatus = BankTransferStatus.None;

    [ViewVariables]
    public int LastTransferRequestId;

    [ViewVariables]
    public int LastTransferAmount;

    [ViewVariables]
    public TimeSpan NextSearchTime;
}
