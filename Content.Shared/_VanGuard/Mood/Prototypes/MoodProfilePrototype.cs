using Content.Shared.Alert;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Mood;

/// <summary>
///     A complete scale of mood bands, from the lowest to the highest value. Profiles make the
///     boundaries, alerts and physical consequences configurable data rather than core code.
/// </summary>
[Prototype("vgMoodProfile")]
public sealed partial class MoodProfilePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     Value a newly initialized moodable mob starts with.
    /// </summary>
    [DataField]
    public float Baseline = 50f;

    [DataField]
    public float Minimum = 0f;

    [DataField]
    public float Maximum = 100f;

    [DataField(required: true)]
    public List<MoodBandDefinition> Bands = new();

    /// <summary>
    ///     Returns the index of the band whose threshold is the highest one at or below
    ///     <paramref name="value"/>. Bands are expected to be ordered by ascending threshold,
    ///     but the method does not rely on that order.
    /// </summary>
    public int GetBandIndex(float value)
    {
        if (Bands.Count == 0)
            return 0;

        var result = 0;
        var best = float.NegativeInfinity;

        for (var i = 0; i < Bands.Count; i++)
        {
            var threshold = Bands[i].Threshold;
            if (threshold <= value && threshold >= best)
            {
                best = threshold;
                result = i;
            }
        }

        return result;
    }
}

[DataDefinition]
public sealed partial class MoodBandDefinition
{
    /// <summary>
    ///     Inclusive lower bound of the band. The band with the greatest threshold not exceeding
    ///     the current value is selected.
    /// </summary>
    [DataField(required: true)]
    public float Threshold;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    [DataField(required: true)]
    public ProtoId<AlertPrototype> Alert;

    [DataField]
    public Color Color = Color.White;

    /// <summary>
    ///     Walk and sprint speed multipliers applied while this band is active.
    ///     One means no change.
    /// </summary>
    [DataField]
    public float WalkSpeedModifier = 1f;

    [DataField]
    public float SprintSpeedModifier = 1f;
}
