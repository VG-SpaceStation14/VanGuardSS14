using Content.Shared._VanGuard.Medicine.Surgery;
using Robust.Client.UserInterface;

namespace Content.Client._VanGuard.Medicine.Surgery;

/// <summary>
///     Client side of the surgery window.
/// </summary>
public sealed class SurgeryBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SurgeryWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = new SurgeryWindow();
        _window.ProcedureSelected += (part, procedure, step) =>
            SendMessage(new SurgeryPerformMessage(part, procedure, step));
        _window.OnClose += Close;
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SurgeryBuiState surgeryState)
            _window?.UpdateState(surgeryState);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        if (_window == null)
            return;

        _window.OnClose -= Close;
        _window.Dispose();
        _window = null;
    }
}
