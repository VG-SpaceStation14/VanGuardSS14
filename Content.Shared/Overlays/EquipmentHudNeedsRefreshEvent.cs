namespace Content.Shared.Overlays;

/// <summary>
/// Raised on a HUD module to ask its HUD effect system to refresh.
/// </summary>
[ByRefEvent]
public record struct EquipmentHudNeedsRefreshEvent;
