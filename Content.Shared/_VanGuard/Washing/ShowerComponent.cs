using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Washing;

/// <summary>
/// A shower that sprays everyone standing on its tile while it is toggled on.
/// </summary>
/// <remarks>
/// The shower does not own any wetness or cleaning logic: it only decides who is under the water and
/// how fast they get wet. Washing itself goes through <see cref="SharedWashingSystem"/>, so showers,
/// sinks and water splashes all produce the same result.
/// </remarks>
[RegisterComponent]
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
    public float WashPerTick = 0.6f;

    /// <summary>
    /// How far from the shower the water reaches.
    /// </summary>
    [DataField]
    public float Range = 0.45f;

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

    /// <summary>
    /// Visual water stream spawned while the shower is running.
    /// </summary>
    [DataField]
    public EntProtoId SprayPrototype = "EffectShowerSpray";

    /// <summary>
    /// The running spray entity, if any.
    /// </summary>
    [ViewVariables]
    public EntityUid? Spray;
}
