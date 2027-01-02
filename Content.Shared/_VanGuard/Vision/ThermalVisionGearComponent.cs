// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Inventory;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Vision;

/// <summary>
/// Relays thermal vision to the wearer while this item is equipped. Unlike the
/// old ADT item, this uses VanGuard's ThermalVisionComponent and action directly.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ThermalVisionGearComponent : Component
{
    [DataField]
    public SlotFlags SlotFlags = SlotFlags.EYES;

    [DataField]
    public bool StartActive = true;

    [DataField]
    public SoundSpecifier? SoundOn;

    [DataField]
    public SoundSpecifier? SoundOff;

    [ViewVariables]
    public EntityUid? User;
}
