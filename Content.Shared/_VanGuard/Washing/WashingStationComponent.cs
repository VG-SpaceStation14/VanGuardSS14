using Content.Shared.Audio;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Washing;

/// <summary>
/// Marks a structure that a person can wash themselves at, like a sink.
/// </summary>
/// <remarks>
/// Washing wets the user (through <see cref="Content.Shared._VanGuard.Wetness.WetnessComponent"/>)
/// and rinses off contamination (through
/// <see cref="Content.Shared._VanGuard.Contamination.ContaminationComponent"/>). It is the "suitable
/// device" half of the wetness interaction; water splashes and puddles are handled elsewhere.
/// </remarks>
[RegisterComponent]
public sealed partial class WashingStationComponent : Component
{
    /// <summary>
    /// Solution that supplies the water.
    /// </summary>
    [DataField]
    public string SolutionName = "tank";

    /// <summary>
    /// Water consumed by a single wash.
    /// </summary>
    [DataField]
    public float WaterPerUse = 20f;

    /// <summary>
    /// How long a wash takes.
    /// </summary>
    [DataField]
    public TimeSpan WashDelay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Wetness applied by a completed wash.
    /// </summary>
    [DataField]
    public float Wetness = 1f;

    /// <summary>
    /// Played once when the wash starts, so the action has immediate feedback.
    /// </summary>
    [DataField]
    public SoundSpecifier WashSound = new SoundPathSpecifier("/Audio/Effects/Fluids/watersplash.ogg",
        AudioParams.Default.WithVariation(SharedContentAudioSystem.DefaultVariation).WithVolume(-3f));

    /// <summary>
    /// Played when the wash finishes.
    /// </summary>
    [DataField]
    public SoundSpecifier WashCompleteSound = new SoundPathSpecifier("/Audio/Effects/Fluids/slosh.ogg",
        AudioParams.Default.WithVariation(SharedContentAudioSystem.DefaultVariation).WithVolume(-3f));
}

[Serializable, NetSerializable]
public sealed partial class WashingStationDoAfterEvent : SimpleDoAfterEvent;
