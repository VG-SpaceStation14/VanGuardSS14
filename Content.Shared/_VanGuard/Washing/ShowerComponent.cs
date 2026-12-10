using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Washing;

/// <summary>
/// A shower that sprays everyone standing on its tile while it is toggled on.
/// </summary>
/// <remarks>
/// The shower does not own any wetness or cleaning logic: it only decides who is under the water and
/// how fast they get wet. Washing itself goes through <see cref="SharedWashingSystem"/>, so showers,
/// sinks and water splashes all produce the same result.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShowerComponent : Component
{
    /// <summary>
    /// Solution that supplies the water.
    /// </summary>
    [DataField]
    public string SolutionName = "tank";

    /// <summary>
    /// Water consumed per spray tick.
    /// </summary>
    [DataField]
    public float WaterPerTick = 2f;

    /// <summary>
    /// Wetness added per spray tick, so a shower soaks gradually instead of instantly.
    /// </summary>
    [DataField]
    public float WetnessPerTick = 0.2f;

    /// <summary>
    /// Contamination rinsed off per spray tick.
    /// </summary>
    [DataField]
    public float WashPerTick = 0.25f;

    /// <summary>
    /// How far from the shower the water reaches. The shower sprays both the tile it is mounted on
    /// and the tile in front of it, so it works whether it is placed on a wall or on the floor.
    /// </summary>
    [DataField]
    public float Range = 0.6f;

    // Offsets per direction, following the reference: the fixture is drawn towards the wall and
    // the water overlay towards the room, so the stream falls in front of the shower.
    // Editable on the server entity for fine tuning.

    [DataField, AutoNetworkedField]
    public Vector2 FixtureOffsetSouth = new(0f, 0.5f);

    [DataField, AutoNetworkedField]
    public Vector2 FixtureOffsetNorth = new(0f, -0.5f);

    [DataField, AutoNetworkedField]
    public Vector2 FixtureOffsetEast = new(-0.5f, 0f);

    [DataField, AutoNetworkedField]
    public Vector2 FixtureOffsetWest = new(0.5f, 0f);

    [DataField, AutoNetworkedField]
    public Vector2 WaterOffsetSouth = new(0f, -0.5f);

    [DataField, AutoNetworkedField]
    public Vector2 WaterOffsetNorth = new(0f, 0.5f);

    [DataField, AutoNetworkedField]
    public Vector2 WaterOffsetEast = new(0.5f, 0f);

    [DataField, AutoNetworkedField]
    public Vector2 WaterOffsetWest = new(-0.5f, 0f);

    /// <summary>
    /// Time between spray ticks.
    /// </summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Time of the next spray tick.
    /// </summary>
    [DataField]
    public TimeSpan NextUpdate;
}
