// Copyright (c) Ephemeral Space contributors; 2024-2026 Starlight
// Source: Ephemeral Space (EphemeralSpace/ephemeral-space), ported via StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
namespace Content.Shared._VanGuard.Camera;

/// <summary>
///     Raised directed by-ref when <see cref="SharedContentEyeSystem.UpdateEyeRotation"/> is called.
///     Should be subscribed to by any systems that want to modify an entity's eye rotation,
///     so that they do not override each other.
/// </summary>
/// <remarks>
///     Counterpart of <see cref="GetEyeOffsetEvent"/>, but for rotation, to use for screenshake.
/// </remarks>
[ByRefEvent]
public record struct GetEyeRotationEvent(Angle Rotation);
