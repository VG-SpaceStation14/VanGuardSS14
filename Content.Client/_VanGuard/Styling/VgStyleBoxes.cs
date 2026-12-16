using Robust.Client.Graphics;
using Robust.Shared.Maths;

namespace Content.Client._VanGuard.Styling;

/// <summary>
///     Factory helpers for Vanguard's shared style boxes. This is intentionally small:
///     it only describes surfaces, not a separate theme system.
/// </summary>
public static class VgStyleBoxes
{
    public static StyleBoxCutCorner CreatePanel(
        Color background,
        Color border,
        float cutSize = 6f,
        float borderThickness = 1f,
        float contentMargin = 0f)
    {
        var box = new StyleBoxCutCorner
        {
            BackgroundColor = background,
            BorderColor = border,
            BorderThickness = borderThickness,
            CutSize = cutSize,
            CutCorners = CutCorner.TopRight | CutCorner.BottomLeft,
        };

        box.SetContentMarginOverride(StyleBox.Margin.All, contentMargin);
        return box;
    }

    public static StyleBoxCutCorner WindowFrame()
    {
        return CreatePanel(
            VgPalette.Background,
            VgPalette.Border,
            cutSize: 10f,
            borderThickness: 1f);
    }

    public static StyleBoxFlat AccentLine()
    {
        return new StyleBoxFlat
        {
            BackgroundColor = VgPalette.Accent,
        };
    }
}
