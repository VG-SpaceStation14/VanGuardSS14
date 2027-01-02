// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Eye;

/// <summary>
/// Adds overlay for client that darkness vision
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedDarkenedVisionSystem))]
public sealed partial class DarkenedVisionComponent : Component
{
    /// <summary>
    /// How much is vision darkened (in tiles from screen edge)
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Strength = 0;

    /// <summary>
    /// If strength is higher than this value users goes blind
    /// </summary>
    [DataField]
    public float BlindTreshold = 8;
}
