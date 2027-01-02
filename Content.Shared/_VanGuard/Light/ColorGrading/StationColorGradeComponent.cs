// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Light.ColorGrading;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class StationColorGradeComponent : Component
{
    /// <summary>
    /// Grade of the station's alert level, null when the level has none.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ColorGradePrototype>? AlertGrade;
}
