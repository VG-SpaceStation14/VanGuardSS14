// Copyright (c) Ephemeral Space contributors; 2024-2026 Starlight
// Source: Ephemeral Space (EphemeralSpace/ephemeral-space), ported via StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Movement.Components;

public sealed partial class ContentEyeComponent
{
    [DataField]
    public Angle BaseRotation = Angle.Zero;
}
