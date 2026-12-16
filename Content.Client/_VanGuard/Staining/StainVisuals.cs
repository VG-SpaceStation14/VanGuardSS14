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
    public const string ShaderId = "Stain";

    /// <summary>
    /// Stains weaker than this are not drawn.
    /// </summary>
    public const float MinVisibleStain = 0.03f;

    /// <summary>
    /// Stain opacity at full contamination.
    /// </summary>
    public const float MaxStainAlpha = 0.68f;

    /// <summary>
    /// Per-item blotch pattern seed, used when a component predates server-side seed assignment.
    /// </summary>
    public static float GetSeed(EntityUid uid)
    {
        unchecked
        {
            var hash = (uint)uid.Id * 2654435761u;
            hash ^= hash >> 16;
            hash *= 0x7FEB352Du;
            hash ^= hash >> 15;
            return (hash & 0xFFFF) / 65535f;
        }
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

    public static ShaderInstance CreateShader(
        IPrototypeManager prototypes,
        EntityUid uid,
        ContaminationComponent? contamination = null,
        string shaderId = ShaderId)
    {
        var shader = prototypes.Index<ShaderPrototype>(shaderId).InstanceUnique();
        ConfigureShader(shader, uid, contamination);
        return shader;
    }

    /// <summary>
    /// Applies the level, pattern and surface style that drive the procedural mask. The shader uses
    /// these to show isolated edge spots first, then central patches and finally a mostly covered
    /// surface, and to make repeated contacts on different items look distinct.
    /// </summary>
    public static void ConfigureShader(ShaderInstance shader, EntityUid uid, ContaminationComponent? contamination)
    {
        var seed = contamination is { PatternSeed: >= 0 }
            ? ((uint)contamination.PatternSeed & 0xFFFF) / 65535f
            : GetSeed(uid);

        shader.SetParameter("stain_seed", seed);
        shader.SetParameter("stain_level", contamination == null ? 0f : Math.Clamp(contamination.Level, 0f, 1f));
        shader.SetParameter("stain_pattern", contamination == null ? 2f : (float)contamination.Pattern);
        shader.SetParameter("stain_surface", contamination == null ? 1f : GetShaderSurface(contamination.Surface));
    }

    private static float GetShaderSurface(ContaminationSurfaceKind surface)
    {
        return surface switch
        {
            ContaminationSurfaceKind.Soft or ContaminationSurfaceKind.Wood => 0f,
            ContaminationSurfaceKind.Glass => 2f,
            ContaminationSurfaceKind.Skin => 3f,
            _ => 1f,
        };
    }
}
