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

    /// <summary>
    ///     Department header surface used by the jobs tab. Keeps the prototype's
    ///     department colour, but builds the box through the shared VG geometry.
    /// </summary>
    public static StyleBoxCutCorner DepartmentHeader(Color departmentColor)
    {
        return CreatePanel(
            departmentColor.WithAlpha(0.22f),
            departmentColor.WithAlpha(0.85f),
            cutSize: 6f,
            borderThickness: 1f,
            contentMargin: 4f);
    }

    /// <summary>
    ///     Department body surface used by the jobs tab.
    /// </summary>
    public static StyleBoxCutCorner DepartmentBody(Color departmentColor)
    {
        return CreatePanel(
            departmentColor.WithAlpha(0.07f),
            departmentColor.WithAlpha(0.45f),
            cutSize: 6f,
            borderThickness: 1f,
            contentMargin: 6f);
    }

    /// <summary>
    ///     Lobby/editor panels keep the background artwork visible like the old
    ///     translucent lobby did, without reintroducing inline Modulate hacks.
    /// </summary>
    public static StyleBoxCutCorner TranslucentPanel()
    {
        return CreatePanel(
            VgPalette.Surface.WithAlpha(0.82f),
            VgPalette.Border.WithAlpha(0.80f),
            cutSize: 6f,
            borderThickness: 1f);
    }
}
