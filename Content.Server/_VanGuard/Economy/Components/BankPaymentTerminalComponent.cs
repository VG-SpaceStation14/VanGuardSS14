using Robust.Shared.Audio;

namespace Content.Server._VanGuard.Economy.Components;

/// <summary>
///     Merchant side of the handheld payment terminal. The terminal remembers the
///     receiving account and the amount to charge until the same account card is
///     presented again.
/// </summary>
[RegisterComponent]
public sealed partial class BankPaymentTerminalComponent : Component
{
    /// <summary>
    ///     Account id locked as the receiving side of payments.
    /// </summary>
    [ViewVariables]
    public string? LockedAccountId;

    /// <summary>
    ///     Amount charged for each card payment while locked.
    /// </summary>
    [ViewVariables]
    public int Amount;

    [DataField]
    public SoundSpecifier AcceptSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    [DataField]
    public SoundSpecifier DenySound = new SoundPathSpecifier("/Audio/Machines/custom_deny.ogg");
}
