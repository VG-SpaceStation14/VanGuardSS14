using Content.Shared._VanGuard.Economy;
using Robust.Client.UserInterface;

namespace Content.Client._VanGuard.Economy.UI;

public sealed class BankPaymentTerminalBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private BankPaymentTerminalWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = new BankPaymentTerminalWindow();
        _window.OnLock += amount => SendMessage(new BankPaymentTerminalLockMessage(amount));
        _window.OnClose += Close;
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is BankPaymentTerminalUiState terminalState)
            _window?.UpdateState(terminalState);
    }

    protected override void Dispose(bool disposing)
    {
        if (_window != null)
            _window.OnClose -= Close;
        _window?.Close();
        base.Dispose(disposing);
    }
}
