// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Combat;

/// <summary>
/// Server-to-client visual hint for a bullet or hitscan impact. It deliberately
/// carries only presentation data; damage and weapon mechanics stay in the normal
/// combat systems.
/// </summary>
[Serializable, NetSerializable]
public sealed class WeaponImpactVisualEvent : EntityEventArgs
{
    public NetCoordinates Coordinates;
    public NetEntity Target;
    public NetEntity? Shooter;
    public Angle Angle;
}
