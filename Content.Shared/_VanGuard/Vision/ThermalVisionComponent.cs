// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Vision;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ThermalVisionComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Active;

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId EffectPrototype = "EffectThermalVision";

    [DataField, AutoNetworkedField]
    public bool UseAlternativeShader;

    /// <summary>
    /// Set when this thermal vision was granted by a piece of gear rather than
    /// being innate. Gear removal can then safely remove it again.
    /// </summary>
    [DataField]
    public bool FromGear;

    [DataField]
    public EntityUid? SourceItem;

    [DataField]
    public SoundSpecifier? SoundOn;

    [DataField]
    public SoundSpecifier? SoundOff;
}
