// Copyright (c) Ephemeral Space contributors; 2024-2026 Starlight
// Source: Ephemeral Space (EphemeralSpace/ephemeral-space), ported via StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Trigger.Components.Effects;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Camera.Trigger;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ScreenshakeUserOnTriggerComponent : BaseXOnTriggerComponent
{
    [DataField] public ScreenshakeParameters? Translation;
    [DataField] public ScreenshakeParameters? Rotation;
}
