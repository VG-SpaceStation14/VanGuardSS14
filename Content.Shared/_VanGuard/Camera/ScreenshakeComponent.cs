// Copyright (c) Ephemeral Space contributors; 2024-2026 Starlight
// Source: Ephemeral Space (EphemeralSpace/ephemeral-space), ported via StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Camera;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ScreenshakeComponent : Component
{
    [DataField, AutoNetworkedField] public HashSet<ScreenshakeCommand> Commands = [];
    public override bool SendOnlyToOwner => true;
}

[DataRecord, Serializable, NetSerializable]
public partial record ScreenshakeCommand(ScreenshakeParameters? Translational, ScreenshakeParameters? Rotational, TimeSpan Start, TimeSpan CalculatedEnd);

[DataDefinition, Serializable, NetSerializable]
public partial record ScreenshakeParameters
{
    [DataField(required: true)] public float Trauma;
    [DataField] public float DecayRate = 1.2f;
    [DataField] public float Frequency = 0.01f;
}
