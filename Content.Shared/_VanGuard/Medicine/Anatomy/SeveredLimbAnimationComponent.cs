using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     Client-side animation data for a freshly severed limb: it flies away from the body and
///     spins before coming to rest.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SeveredLimbAnimationComponent : Component
{
    [DataField, AutoNetworkedField]
    public Vector2 StartOffset;

    [DataField, AutoNetworkedField]
    public TimeSpan StartedAt;

    [DataField]
    public float Duration = 0.45f;
}
