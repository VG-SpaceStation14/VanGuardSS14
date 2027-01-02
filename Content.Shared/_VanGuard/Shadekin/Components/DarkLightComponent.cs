// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Shadekin.Components;

/// <summary>
/// DarkLight Ents will be ingored by the "Light Sensetivity Check"
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DarkLightComponent : Component;
