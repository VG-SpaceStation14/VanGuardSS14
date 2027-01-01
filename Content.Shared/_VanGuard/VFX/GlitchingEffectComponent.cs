// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.VFX;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GlitchingEffectComponent : Component
{
    [ViewVariables(VVAccess.ReadWrite), AutoNetworkedField]
    public bool Animated;

    [ViewVariables(VVAccess.ReadWrite), AutoNetworkedField]
    public float Intensity = 0;

    [ViewVariables, AutoNetworkedField] public TimeSpan StartAt = TimeSpan.MaxValue;
    [ViewVariables, AutoNetworkedField] public TimeSpan FinishAt = TimeSpan.MaxValue;
    [ViewVariables, AutoNetworkedField] public TimeSpan RampDuration = TimeSpan.FromSeconds(1);
}
