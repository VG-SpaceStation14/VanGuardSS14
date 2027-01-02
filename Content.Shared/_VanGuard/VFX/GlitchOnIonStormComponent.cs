// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.VFX;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GlitchOnIonStormComponent : Component
{
    [DataField, AutoNetworkedField] public TimeSpan Duration = TimeSpan.FromSeconds(10);
    [DataField, AutoNetworkedField] public TimeSpan Ramp = TimeSpan.FromSeconds(1);
}
