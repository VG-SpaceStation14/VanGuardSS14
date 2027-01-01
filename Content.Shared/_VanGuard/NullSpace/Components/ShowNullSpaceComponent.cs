// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.NullSpace.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShowNullSpaceComponent : Component
{
    /// <summary>
    /// Should its show the shader of nullspace?
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ShowShader = false;
}
