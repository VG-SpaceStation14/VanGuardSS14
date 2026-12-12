using System.Numerics;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     The health doll widget placed in the game screen next to the alerts, like in SS13/Goob.
/// </summary>
public sealed class HealthDollGui : SpriteDollView
{
    public HealthDollGui()
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = SetSize = new Vector2(64f, 64f);
    }
}
