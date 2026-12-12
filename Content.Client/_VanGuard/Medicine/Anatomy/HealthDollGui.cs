using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     The health doll widget placed in the game screen next to the alerts, like in SS13/Goob.
/// </summary>
public sealed class HealthDollGui : SpriteDollView
{
    public event Action? ReportRequested;

    public HealthDollGui()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = SetSize = new Vector2(64f, 64f);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        // Keep clicks on the doll out of the viewport input path.
        args.Handle();
        ReportRequested?.Invoke();
    }
}
