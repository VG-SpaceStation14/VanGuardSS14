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

public readonly record struct PartVisual(UIBox2 Box, Color BaseColor, Color DamageColor, bool Bleeding);

public readonly record struct TargetZone(string Part, UIBox2 Box, bool Enabled);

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

            handle.DrawRect(box, visual.BaseColor);
            handle.DrawRect(box, visual.DamageColor.WithAlpha(0.65f));

            if (!visual.Bleeding)
                continue;

            var dot = new UIBox2(box.Right - 3f, box.Bottom - 3f, box.Right, box.Bottom);
            handle.DrawRect(dot, Color.FromHex("#b91c1c"));
        }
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

            var color = !zone.Enabled
                ? Color.FromHex("#2b2f36")
                : zone.Part == Selected
                    ? Color.FromHex("#22c55e")
                    : zone.Part == _hovered
                        ? Color.FromHex("#facc15")
                        : Color.FromHex("#64748b");

            handle.DrawRect(box, color);
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        var hovered = ZoneAt(args.RelativePosition);
        if (hovered == _hovered)
            return;

        _hovered = hovered;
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
