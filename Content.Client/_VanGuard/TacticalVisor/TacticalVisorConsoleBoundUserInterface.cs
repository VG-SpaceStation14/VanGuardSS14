using Content.Shared._VanGuard.TacticalVisor;
using Robust.Client.UserInterface;

namespace Content.Client._VanGuard.TacticalVisor;

public sealed class TacticalVisorConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private TacticalVisorConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<TacticalVisorConsoleWindow>();
        _window.OrderIssued += SendMessage;
        _window.RequestRoster();
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is TacticalVisorRosterMessage roster)
            _window?.SetRoster(roster);
    }
}
