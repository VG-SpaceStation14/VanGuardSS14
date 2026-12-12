using System.Linq;
using System.Numerics;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.Body;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Medicine.Anatomy;

public readonly record struct PartVisual(UIBox2 Box, string Part, Color BaseColor, Color DamageColor, bool Bleeding);

public readonly record struct TargetZone(string Part, UIBox2 Box, bool Enabled, float Health, bool Bleeding);

/// <summary>
///     Procedurally drawn damage doll. Layout, colors and part set come from anatomy prototypes
///     and replicated part components, so every species and every extra part is supported without
///     per-species artwork.
/// </summary>
public sealed class AnatomyDollControl : Control
{
    public Vector2 Canvas = new(64f, 96f);
    public List<PartVisual> Visuals = new();

    public AnatomyDollControl()
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = SetSize = new Vector2(128f, 192f);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (Visuals.Count == 0)
            return;

        var scale = MathF.Min(Size.X / Canvas.X, Size.Y / Canvas.Y);
        var origin = (Size - Canvas * scale) / 2f;

        foreach (var visual in Visuals)
        {
            var topLeft = origin + new Vector2(visual.Box.Left, visual.Box.Top) * scale;
            var bottomRight = origin + new Vector2(visual.Box.Right, visual.Box.Bottom) * scale;
            var box = new UIBox2(topLeft, bottomRight);
            var round = IsRound(visual.Part);

            if (round)
            {
                var center = (topLeft + bottomRight) / 2f;
                var radius = MathF.Min(box.Width, box.Height) / 2f;
                handle.DrawCircle(center, radius, visual.BaseColor);
                handle.DrawCircle(center, radius, visual.DamageColor.WithAlpha(0.65f));
                handle.DrawCircle(center, radius, visual.BaseColor.WithAlpha(0.9f), false);
            }
            else
            {
                handle.DrawRect(box, visual.BaseColor);
                handle.DrawRect(box, visual.DamageColor.WithAlpha(0.65f));
                DrawBorder(handle, box, visual.BaseColor.WithAlpha(0.9f), 1f);
            }

            if (!visual.Bleeding)
                continue;

            var dot = new UIBox2(box.Right - 3f, box.Bottom - 3f, box.Right, box.Bottom);
            handle.DrawRect(dot, Color.FromHex("#b91c1c"));
        }
    }

    private static bool IsRound(string part)
    {
        return part is "Head" or "HandLeft" or "HandRight" or "FootLeft" or "FootRight";
    }

    internal static void DrawBorder(DrawingHandleScreen handle, UIBox2 box, Color color, float width)
    {
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Right, box.Top + width), color);
        handle.DrawRect(new UIBox2(box.Left, box.Bottom - width, box.Right, box.Bottom), color);
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Left + width, box.Bottom), color);
        handle.DrawRect(new UIBox2(box.Right - width, box.Top, box.Right, box.Bottom), color);
    }
}

/// <summary>
///     Procedurally drawn targeting widget. Hovering highlights the part, clicking selects it.
///     Zones come from anatomy prototypes; parts the current body does not have are drawn dim and
///     rejected by the server as well.
/// </summary>
public sealed class TargetingControl : Control
{
    public Vector2 Canvas = new(96f, 96f);
    public List<TargetZone> Zones = new();

    public string? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value)
                return;

            _selected = value;
        }
    }

    private string? _selected;

    public event Action<string>? PartSelected;

    private string? _hovered;

    public TargetingControl()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = SetSize = new Vector2(150f, 150f);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = MathF.Min(Size.X / Canvas.X, Size.Y / Canvas.Y);
        var origin = (Size - Canvas * scale) / 2f;

        foreach (var zone in Zones)
        {
            var topLeft = origin + new Vector2(zone.Box.Left, zone.Box.Top) * scale;
            var bottomRight = origin + new Vector2(zone.Box.Right, zone.Box.Bottom) * scale;
            var box = new UIBox2(topLeft, bottomRight);

            if (!zone.Enabled)
            {
                handle.DrawRect(box, Color.FromHex("#2b2f36"));
                AnatomyDollControl.DrawBorder(handle, box, Color.FromHex("#15181d"), 1f);
                continue;
            }

            var health = zone.Health;
            var color = health > 0.66f
                ? Color.FromHex("#22c55e")
                : health > 0.33f
                    ? Color.FromHex("#eab308")
                    : Color.FromHex("#ef4444");

            handle.DrawRect(box, color.WithAlpha(0.55f));
            AnatomyDollControl.DrawBorder(handle, box, color, 1f);

            if (zone.Part == Selected)
                AnatomyDollControl.DrawBorder(handle, box, Color.FromHex("#4ade80"), 2f);
            else if (zone.Part == _hovered)
                AnatomyDollControl.DrawBorder(handle, box, Color.White, 2f);

            if (zone.Bleeding)
            {
                var dot = new UIBox2(box.Right - 4f, box.Bottom - 4f, box.Right, box.Bottom);
                handle.DrawRect(dot, Color.FromHex("#b91c1c"));
            }
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        var hovered = ZoneAt(args.RelativePosition);
        if (hovered == _hovered)
            return;

        _hovered = hovered;

        if (hovered == null)
        {
            ToolTip = null;
            return;
        }

        var zone = Zones.FirstOrDefault(z => z.Part == hovered);
        var name = Loc.GetString($"vg-anatomy-part-{hovered.ToLowerInvariant()}");
        ToolTip = zone.Enabled
            ? $"{name} — {(int) (zone.Health * 100f)}%"
            : $"{name} ({Loc.GetString("vg-targeting-unavailable")})";
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        var zone = ZoneAt(args.RelativePosition);
        if (zone == null)
            return;

        var enabled = Zones.First(z => z.Part == zone).Enabled;
        if (!enabled)
            return;

        PartSelected?.Invoke(zone);
    }

    private string? ZoneAt(Vector2 point)
    {
        var scale = MathF.Min(Size.X / Canvas.X, Size.Y / Canvas.Y);
        var origin = (Size - Canvas * scale) / 2f;
        var canvasPoint = (point - origin) / scale;

        foreach (var zone in Zones)
        {
            if (canvasPoint.X >= zone.Box.Left && canvasPoint.X <= zone.Box.Right
                && canvasPoint.Y >= zone.Box.Top && canvasPoint.Y <= zone.Box.Bottom)
                return zone.Part;
        }

        return null;
    }
}
