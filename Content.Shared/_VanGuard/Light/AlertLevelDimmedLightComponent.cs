// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
﻿using Content.Shared.Light.Components;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Light;

/// <summary>
/// Added to a <see cref="PoweredLightComponent"/> entity when an alert level affects its brightness.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class AlertLevelDimmedLightComponent : Component
{
    [DataField, AutoNetworkedField] public float LightEnergyMultiplier = 1.0f;
}
