namespace Content.Shared.Humanoid.Markings.ColoringTypes;

/// <summary>
///     Colors a marking layer with a lighter or darker shade of the character's skin color.
///     Used by natural secondary areas (underbellies, belly patches) that have no dedicated
///     palette slot but still have to stay in the same color family as the body.
/// </summary>
public sealed partial class SkinShadeColoring : LayerColoringType
{
    /// <summary>
    ///     Amount added to the HSV value. Positive values lighten the skin color, negative values darken it.
    /// </summary>
    [DataField]
    public float ValueOffset = 0.25f;

    /// <summary>
    ///     Multiplier applied to the HSV saturation.
    /// </summary>
    [DataField]
    public float SaturationScale = 0.65f;

    /// <summary>
    ///     Optional shift of the hue, in HSV units (0 to 1).
    /// </summary>
    [DataField]
    public float HueOffset;

    public override Color? GetCleanColor(Color? skin, Color? eyes, List<Marking> otherMarkings)
    {
        if (skin == null)
            return null;

        var hsv = Color.ToHsv(skin.Value);
        hsv.X += HueOffset;
        hsv.X -= MathF.Floor(hsv.X);
        hsv.Y = Math.Clamp(hsv.Y * SaturationScale, 0f, 1f);
        hsv.Z = Math.Clamp(hsv.Z + ValueOffset, 0f, 1f);

        return Color.FromHsv(hsv);
    }
}
