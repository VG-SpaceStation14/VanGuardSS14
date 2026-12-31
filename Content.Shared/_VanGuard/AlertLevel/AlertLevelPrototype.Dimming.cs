// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
namespace Content.Shared.AlertLevel;

public sealed partial class AlertLevelPrototype
{
    /// <summary>
    /// Will this alert level dim regular lights, and with what multiplier?
    /// </summary>
    [DataField("dimmedLightMultiplier")]
    public float? DimmedLightMultiplier { get; private set; }
}
