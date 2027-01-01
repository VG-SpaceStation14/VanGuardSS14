// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Eye;

/// <summary>
/// Piece of gear that darkens the user vision
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(VisionDarkenerSystem))]
public sealed partial class VisionDarkenerComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Strength = 0;
}
