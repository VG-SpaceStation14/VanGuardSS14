using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Economy;

/// <summary>
///     State of the merchant side of the payment terminal: the account currently
///     receiving payments and the amount that will be charged for each payment.
/// </summary>
[Serializable, NetSerializable]
public sealed class BankPaymentTerminalUiState(bool locked, int amount, string owner) : BoundUserInterfaceState
{
    public readonly bool Locked = locked;
    public readonly int Amount = amount;
    public readonly string Owner = owner;
}

/// <summary>
///     Toggles the merchant lock. When unlocked, the active-hand ID card is used
///     to bind the receiving account. When locked, the same card unlocks it.
/// </summary>
[Serializable, NetSerializable]
public sealed class BankPaymentTerminalLockMessage(int amount) : BoundUserInterfaceMessage
{
    public readonly int Amount = amount;
}

[Serializable, NetSerializable]
public enum BankPaymentTerminalUiKey : byte
{
    Key,
}
