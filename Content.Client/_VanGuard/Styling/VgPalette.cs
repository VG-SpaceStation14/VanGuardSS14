using Content.Client.Stylesheets.Palette;
using Robust.Shared.Maths;

namespace Content.Client._VanGuard.Styling;

/// <summary>
///     Shared Vanguard UI palette. The values are deliberately kept in one place so
///     console windows do not grow their own local colors again.
/// </summary>
public static class VgPalette
{
    public static readonly Color Background = Color.FromHex("#111111");
    public static readonly Color Surface = Color.FromHex("#1C1C1C");
    public static readonly Color SurfaceRaised = Color.FromHex("#242424");
    public static readonly Color SurfaceHover = Color.FromHex("#303030");
    public static readonly Color SurfacePressed = Color.FromHex("#171717");
    public static readonly Color SurfaceDisabled = Color.FromHex("#1A1A1A");
    public static readonly Color SurfaceInset = Color.FromHex("#131313");
    public static readonly Color SurfaceDeep = Color.FromHex("#171717");
    public static readonly Color Border = Color.FromHex("#333333");
    public static readonly Color BorderStrong = Color.FromHex("#4A4A4A");
    public static readonly Color BorderSubtle = Color.FromHex("#2A2A2A");
    public static readonly Color Text = Color.FromHex("#EEEEEE");
    public static readonly Color TextMuted = Color.FromHex("#999999");
    public static readonly Color Accent = Color.FromHex("#E8693A");
    public static readonly Color AccentHover = Color.FromHex("#F07A4A");
    public static readonly Color AccentPressed = Color.FromHex("#C8562B");
    public static readonly Color AccentDisabled = Color.FromHex("#6E3B27");
    public static readonly Color AccentSurface = Color.FromHex("#2A1710");
    public static readonly Color AccentSurfaceHover = Color.FromHex("#342015");
    public static readonly Color AccentSurfaceDark = Color.FromHex("#1B0E09");
    public static readonly Color AccentText = Color.FromHex("#F08A60");
    public static readonly Color AccentTextMuted = Color.FromHex("#C78C72");
    public static readonly Color SuccessText = Color.FromHex("#72D47D");
    public static readonly Color WarningText = Color.FromHex("#D4C172");
    public static readonly Color DangerText = Color.FromHex("#D67272");

    public static readonly ColorPalette SurfacePalette = new(
        Base: Surface,
        LightnessShift: 0f,
        ChromaShift: 0f,
        Element: SurfaceRaised,
        HoveredElement: SurfaceHover,
        PressedElement: SurfacePressed,
        DisabledElement: SurfaceDisabled,
        Background: Surface,
        BackgroundLight: SurfaceRaised,
        BackgroundDark: SurfaceDeep,
        Text: Text,
        TextDark: TextMuted);

    // Interactive controls (buttons, tree selections, list selections) need to sit
    // above the neutral panel surfaces. The previous SurfacePalette reuse made them
    // collapse into the panels, so this palette restores a dedicated control layer.
    public static readonly ColorPalette ControlPalette = new(
        Base: Color.FromHex("#3A3A3A"),
        LightnessShift: 0f,
        ChromaShift: 0f,
        Element: Color.FromHex("#303030"),
        HoveredElement: Color.FromHex("#3E3E3E"),
        PressedElement: SurfacePressed,
        DisabledElement: Color.FromHex("#242424"),
        Background: Surface,
        BackgroundLight: SurfaceRaised,
        BackgroundDark: SurfaceDeep,
        Text: Text,
        TextDark: TextMuted);

    public static readonly ColorPalette AccentPalette = new(
        Base: Accent,
        LightnessShift: 0f,
        ChromaShift: 0f,
        Element: Accent,
        HoveredElement: AccentHover,
        PressedElement: AccentPressed,
        DisabledElement: AccentDisabled,
        Background: AccentSurface,
        BackgroundLight: AccentSurfaceHover,
        BackgroundDark: AccentSurfaceDark,
        Text: AccentText,
        TextDark: AccentTextMuted);
}
