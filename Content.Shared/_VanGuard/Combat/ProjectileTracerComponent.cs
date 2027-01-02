using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._VanGuard.Combat;

/// <summary>
/// Adds a short tracer sprite layer to a projectile. The bullet itself remains
/// the regular projectile sprite; this layer follows it like a laser bolt.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ProjectileTracerComponent : Component
{
    [DataField]
    public SpriteSpecifier? Trace;

    [DataField]
    public Color Color = Color.FromHex("#FFFFFFCC");
}
