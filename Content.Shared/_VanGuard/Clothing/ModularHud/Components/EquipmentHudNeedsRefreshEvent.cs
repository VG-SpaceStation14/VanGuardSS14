// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
// Modular HUD origin: Moffstation; adapted to VanGuard.
namespace Content.Shared._VanGuard.Clothing.ModularHud.Components;

/// <summary>
/// Raised on a HUD module to ask its HUD effect system to refresh.
/// </summary>
[ByRefEvent]
public record struct EquipmentHudNeedsRefreshEvent;
