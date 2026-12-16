using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Maths;

namespace Content.Client._VanGuard.Styling;

/// <summary>
///     A flat style box with clipped corners. Used by the Vanguard UI to keep the
///     angular window language without baking every surface into a texture.
/// </summary>
[Flags]
public enum CutCorner
{
    None = 0,
    TopLeft = 1 << 0,
    TopRight = 1 << 1,
    BottomRight = 1 << 2,
    BottomLeft = 1 << 3,

    Top = TopLeft | TopRight,
    Right = TopRight | BottomRight,
    Bottom = BottomRight | BottomLeft,
    Left = TopLeft | BottomLeft,
    All = Top | Bottom,
}

public sealed class StyleBoxCutCorner : StyleBox
{
    public Color BackgroundColor { get; set; }
    public Color BorderColor { get; set; }

    /// <summary>
    ///     Border width in virtual pixels. Applied uniformly to all sides.
    /// </summary>
    public float BorderThickness { get; set; }

    /// <summary>
    ///     Size of the corner cut in virtual pixels.
    /// </summary>
    public float CutSize { get; set; } = 6f;

    public CutCorner CutCorners { get; set; } = CutCorner.TopRight | CutCorner.BottomLeft;

    private readonly Vector2[] _shapeBuffer = new Vector2[8];

    public StyleBoxCutCorner()
    {
    }

    public StyleBoxCutCorner(StyleBoxCutCorner other)
        : base(other)
    {
        BackgroundColor = other.BackgroundColor;
        BorderColor = other.BorderColor;
        BorderThickness = other.BorderThickness;
        CutSize = other.CutSize;
        CutCorners = other.CutCorners;
    }

    protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        var minSide = MathF.Min(box.Width, box.Height);
        var cut = MathF.Min(CutSize * uiScale, minSide * 0.5f);

        if (cut <= 0f || CutCorners == CutCorner.None)
        {
            handle.DrawRect(box, BackgroundColor);
            return;
        }

        var border = MathF.Min(BorderThickness * uiScale, minSide * 0.5f);
        if (border <= 0f)
        {
            DrawShape(handle, box, cut, BackgroundColor);
            return;
        }

        DrawShape(handle, box, cut, BorderColor);

        var inner = new UIBox2(
            box.Left + border,
            box.Top + border,
            box.Right - border,
            box.Bottom - border);

        if (inner.Width <= 0f || inner.Height <= 0f)
            return;

        DrawShape(handle, inner, MathF.Max(0f, cut - border), BackgroundColor);
    }

    protected override float GetDefaultContentMargin(Margin margin)
    {
        return BorderThickness;
    }

    private void DrawShape(DrawingHandleScreen handle, UIBox2 box, float cut, Color color)
    {
        var vertices = _shapeBuffer;
        var count = BuildShape(box, cut, CutCorners, vertices);
        for (var i = 0; i < count / 2; i++)
        {
            var temp = vertices[i];
            vertices[i] = vertices[count - 1 - i];
            vertices[count - 1 - i] = temp;
        }

        // Robust's flat primitive helper converts the colour to linear and then the
        // vertex shader converts it again. Compensate so cut-corner surfaces match
        // StyleBoxFlat instead of rendering near-black.
        var modulate = handle.Modulate;
        var primitiveColor = Color.ToSrgb(color * modulate);
        handle.Modulate = Color.White;
        try
        {
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, vertices.AsSpan(0, count), primitiveColor);
        }
        finally
        {
            handle.Modulate = modulate;
        }
    }

    private static int BuildShape(UIBox2 box, float cut, CutCorner corners, Span<Vector2> vertices)
    {
        var left = box.Left;
        var top = box.Top;
        var right = box.Right;
        var bottom = box.Bottom;

        var count = 0;

        if (corners.HasFlag(CutCorner.TopLeft))
        {
            vertices[count++] = new Vector2(left, top + cut);
            vertices[count++] = new Vector2(left + cut, top);
        }
        else
        {
            vertices[count++] = new Vector2(left, top);
        }

        if (corners.HasFlag(CutCorner.TopRight))
        {
            vertices[count++] = new Vector2(right - cut, top);
            vertices[count++] = new Vector2(right, top + cut);
        }
        else
        {
            vertices[count++] = new Vector2(right, top);
        }

        if (corners.HasFlag(CutCorner.BottomRight))
        {
            vertices[count++] = new Vector2(right, bottom - cut);
            vertices[count++] = new Vector2(right - cut, bottom);
        }
        else
        {
            vertices[count++] = new Vector2(right, bottom);
        }

        if (corners.HasFlag(CutCorner.BottomLeft))
        {
            vertices[count++] = new Vector2(left + cut, bottom);
            vertices[count++] = new Vector2(left, bottom - cut);
        }
        else
        {
            vertices[count++] = new Vector2(left, bottom);
        }

        return count;
    }
}
