// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Explosion.Components;

/// <summary>
/// Soot left on a grid by explosions. Each entry is a tile and how dirty it is, from 1 to 255.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SootGridComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<Vector2i, byte> Tiles = new();
}
