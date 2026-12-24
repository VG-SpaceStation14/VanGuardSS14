using System.Linq;
using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Robust.Client.ResourceManagement;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Loads and caches anatomical doll textures.
/// </summary>
public static class AnatomyTextures
{
    public const string DollRsi = "/Textures/_VanGuard/Medical/Doll/doll.rsi";
    public const string ZoneRsi = "/Textures/_VanGuard/Medical/Targeting/zone_sel.rsi";

    private static readonly Dictionary<(string Rsi, string State), Texture?> Cache = new();

    private static readonly Dictionary<string, Texture?> TextureCache = new();

    // Static caches are shared by all client instances in the test process. Integration
    // tests can run several clients concurrently, so all access must be serialized.
    private static readonly object CacheLock = new();

    public static Texture? GetTexture(string path)
    {
        lock (CacheLock)
        {
            if (TextureCache.TryGetValue(path, out var cached))
                return cached;

            Texture? texture = null;
            try
            {
                texture = IoCManager.Resolve<IResourceCache>().GetResource<TextureResource>(new ResPath(path)).Texture;
            }
            catch (Exception)
            {
                texture = null;
            }

            TextureCache[path] = texture;
            return texture;
        }
    }

    public static Texture? Get(string rsi, string state)
    {
        var key = (rsi, state);
        lock (CacheLock)
        {
            if (Cache.TryGetValue(key, out var cached))
                return cached;

            Texture? texture = null;
            try
            {
                var ent = IoCManager.Resolve<IEntityManager>();
                texture = ent.System<SpriteSystem>().Frame0(new SpriteSpecifier.Rsi(new ResPath(rsi), state));
            }
            catch (Exception)
            {
                // Missing states are treated as absent art rather than a crash; the doll simply skips them.
                texture = null;
            }

            Cache[key] = texture;
            return texture;
        }
    }

    /// <summary>
    ///     Maps an integrity ratio to one of the six sprite damage levels (0 is healthy).
    /// </summary>
    public static int Level(float ratio)
    {
        return ratio > 0.9f ? 0
            : ratio > 0.75f ? 1
            : ratio > 0.55f ? 2
            : ratio > 0.35f ? 3
            : ratio > 0.15f ? 4
            : 5;
    }
}

/// <summary>
///     A non-interactive stack of doll sprites. Positions are baked into the 32x32 RSI states.
/// </summary>
[Virtual]
public class SpriteDollView : UIWidget
{
    public const float Canvas = 32f;

    public List<Texture> Layers = new();

    public SpriteDollView()
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = SetSize = new Vector2(96f, 96f);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        DrawDoll(handle, Layers, Size, UIScale);
    }

    internal static UIBox2 GetCanvasRect(Vector2 size, float uiScale)
    {
        var physicalSize = size * uiScale;
        var scale = MathF.Min(physicalSize.X / Canvas, physicalSize.Y / Canvas);
        var origin = (physicalSize - new Vector2(Canvas) * scale) / 2f;
        return UIBox2.FromDimensions(origin, new Vector2(Canvas) * scale);
    }

    internal static void DrawDoll(DrawingHandleScreen handle, List<Texture> layers, Vector2 size, float uiScale)
    {
        var rect = GetCanvasRect(size, uiScale);
        foreach (var layer in layers)
            handle.DrawTextureRect(layer, rect);
    }

    internal static Vector2 ToCanvas(Vector2 point, Vector2 size, float uiScale)
    {
        var rect = GetCanvasRect(size, uiScale);
        var physicalPoint = point * uiScale;
        return (physicalPoint - rect.TopLeft) / (rect.Width / Canvas);
    }
}

public readonly record struct TargetZone(
    string Part,
    UIBox2 Box,
    bool Enabled,
    float Health,
    bool Bleeding,
    Texture? Hover,
    Texture? Selected,
    ulong[]? Mask);

/// <summary>
///     Interactive targeting doll: the sprite doll is the clickable surface, and the highlighted
///     zone is drawn from the corresponding zone_sel sprite.
/// </summary>
public sealed class TargetingControl : SpriteDollView
{
    public List<TargetZone> Zones = new();
    public event Action<string>? PartSelected;

    public string? Selected
    {
        get => _selected;
        set => _selected = value;
    }

    private string? _selected;
    private string? _hovered;

    public TargetingControl()
    {
        MouseFilter = MouseFilterMode.Stop;
        // Original VanGuard/SS13 selector size. Drawing and hit testing use UIScale so it
        // remains inside the HUD at any user interface scale.
        MinSize = SetSize = new Vector2(96f, 96f);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var rect = GetCanvasRect(Size, UIScale);

        // The selector follows the UI theme, exactly like SS13/old VanGuard. The resource cache
        // falls back to the Default theme when the current theme has no target_doll.png.
        var background = Theme.ResolveTextureOrNull("target_doll");
        if (background != null)
            handle.DrawTextureRect(background.Texture, rect);
        else if (AnatomyTextures.GetTexture("/Textures/_VanGuard/Interface/Targeting/target_doll.png") is { } fallback)
            handle.DrawTextureRect(fallback, rect);

        if (_hovered is { } hovered)
        {
            var zone = Zones.FirstOrDefault(z => z.Part == hovered);
            if (zone.Hover is { } hover)
                handle.DrawTextureRect(hover, rect);
        }

        if (_selected is { } selected)
        {
            var zone = Zones.FirstOrDefault(z => z.Part == selected);
            if (zone.Selected is { } texture)
                handle.DrawTextureRect(texture, rect);
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        var hovered = ZoneAt(args.RelativePosition);
        if (hovered == _hovered)
            return;

        _hovered = hovered;
        ToolTip = null;
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        // Key-up must be consumed together with key-down, otherwise releasing the mouse over
        // the HUD falls through into viewport input (which can have an invalid eye/map).
        if (args.Function == EngineKeyFunctions.UIClick)
            args.Handle();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        var zone = ZoneAt(args.RelativePosition);

        // Consume every click on the widget: leaking it to the viewport turns UI clicks into
        // attacks and can hit the player or feed invalid coordinates into input handling.
        args.Handle();

        if (zone == null)
            return;

        if (!Zones.First(z => z.Part == zone).Enabled)
            return;

        PartSelected?.Invoke(zone);
    }

    private string? ZoneAt(Vector2 point)
    {
        var canvasPoint = ToCanvas(point, Size, UIScale);

        var x = (int) MathF.Floor(canvasPoint.X);
        var y = (int) MathF.Floor(canvasPoint.Y);

        foreach (var zone in Zones)
        {
            if (zone.Mask is { } mask)
            {
                if (x < 0 || x > 31 || y < 0 || y > 31)
                    continue;

                if ((mask[y] & (1UL << x)) != 0)
                    return zone.Part;
            }
            else if (canvasPoint.X >= zone.Box.Left && canvasPoint.X <= zone.Box.Right
                     && canvasPoint.Y >= zone.Box.Top && canvasPoint.Y <= zone.Box.Bottom)
            {
                return zone.Part;
            }
        }

        return null;
    }
}
