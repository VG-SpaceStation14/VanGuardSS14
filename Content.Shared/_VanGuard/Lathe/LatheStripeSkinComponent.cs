namespace Content.Shared._VanGuard.Lathe;

/// <summary>
/// Marks a lathe prototype as a department stripe skin and stores the stripe colour.
/// </summary>
[RegisterComponent]
public sealed partial class LatheStripeSkinComponent : Component
{
    [DataField]
    public Color Color = Color.White;
}
