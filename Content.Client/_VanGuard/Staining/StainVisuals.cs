using Content.Shared._VanGuard.Contamination;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Staining;

/// <summary>
/// Shared visual parameters of contamination stains, used by both the sprite layer overlays and the
/// flat item icons in storage windows.
/// </summary>
public static class StainVisuals
{
    public const string ShaderId = "VGStain";

    /// <summary>
    /// Stains weaker than this are not drawn.
    /// </summary>
    public const float MinVisibleStain = 0.03f;

    /// <summary>
    /// Stain opacity at full contamination.
    /// </summary>
    public const float MaxStainAlpha = 0.68f;

    /// <summary>
    /// Per-item blotch pattern seed.
    /// </summary>
    public static float GetSeed(EntityUid uid)
    {
        return uid.GetHashCode() % 97 * 0.137f;
    }

    /// <summary>
    /// Colour and opacity of the stain layer for a contaminated entity.
    /// </summary>
    public static Color GetColor(ContaminationComponent contamination)
    {
        var level = Math.Clamp(contamination.Level, 0f, 1f);

        // Square root makes a light splash clearly visible while still letting a soaked garment get
        // much darker.
        return contamination.StainColor.WithAlpha(MathF.Sqrt(level) * MaxStainAlpha);
    }

    public static ShaderInstance CreateShader(IPrototypeManager prototypes, EntityUid uid)
    {
        var shader = prototypes.Index<ShaderPrototype>(ShaderId).InstanceUnique();
        shader.SetParameter("stain_seed", GetSeed(uid));
        return shader;
    }
}
