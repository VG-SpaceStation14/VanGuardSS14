using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Contamination;

/// <summary>
/// Surface material of an entity, used to decide how readily it takes, gives off and washes away
/// contamination.
/// </summary>
[Serializable, NetSerializable]
public enum ContaminationSurfaceKind : byte
{
    Unknown = 0,
    Soft,
    Hard,
    Glass,
    Skin,
    Wood,
}

/// <summary>
/// How a stain is spread over a surface. The same amount of grime looks different when it arrived
/// as a splash, was smeared on by contact or soaked in from a dirty environment.
/// </summary>
[Serializable, NetSerializable]
public enum ContaminationPattern : byte
{
    Splash = 0,
    Smear,
    Soak,
}

/// <summary>
/// Multipliers for one surface material.
/// </summary>
public readonly record struct ContaminationSurfaceProfile(
    float Absorption,
    float Transfer,
    float WashSpeed);

/// <summary>
/// Pure contamination rules shared by the server and the visualisers.
/// </summary>
public static class ContaminationRules
{
    /// <summary>
    /// A fresh surface starts showing isolated spots.
    /// </summary>
    public const float SpottedThreshold = 0.03f;

    /// <summary>
    /// Separate patches have started to grow in the middle of the surface.
    /// </summary>
    public const float PatchedThreshold = 0.25f;

    /// <summary>
    /// Large parts of the surface are covered.
    /// </summary>
    public const float HeavyThreshold = 0.60f;

    /// <summary>
    /// The surface is effectively covered in grime.
    /// </summary>
    public const float CoveredThreshold = 0.85f;

    /// <summary>
    /// Exponent of the diminishing return curve: each further exposure adds less than the last.
    /// A value below one still lets long exposure eventually cover the whole surface.
    /// </summary>
    public const float DiminishingExponent = 0.65f;

    public static ContaminationPhase GetPhase(float level)
    {
        if (level >= CoveredThreshold)
            return ContaminationPhase.Covered;
        if (level >= HeavyThreshold)
            return ContaminationPhase.Heavy;
        if (level >= PatchedThreshold)
            return ContaminationPhase.Patched;
        if (level >= SpottedThreshold)
            return ContaminationPhase.Spotted;
        return ContaminationPhase.Clean;
    }

    public static ContaminationSurfaceProfile GetProfile(ContaminationSurfaceKind surface)
    {
        return surface switch
        {
            // Cloth and other porous surfaces soak more up and keep it longer.
            ContaminationSurfaceKind.Soft => new(1.20f, 0.75f, 1.00f),
            ContaminationSurfaceKind.Wood => new(1.00f, 0.80f, 1.00f),
            // Smooth metal and plastic take less, give it off more readily and are easier to wash.
            ContaminationSurfaceKind.Hard => new(0.70f, 1.00f, 1.15f),
            ContaminationSurfaceKind.Glass => new(0.55f, 1.10f, 1.30f),
            // Skin picks up blood well but does not absorb it like cloth.
            ContaminationSurfaceKind.Skin => new(0.95f, 0.90f, 1.00f),
            _ => new(0.85f, 1.00f, 1.10f),
        };
    }

    /// <summary>
    /// Larger items have more surface, so the same amount of grime covers them less densely.
    /// </summary>
    public static float GetItemSizeFactor(int weight)
    {
        return weight switch
        {
            <= 1 => 1.15f,
            <= 2 => 1.05f,
            <= 4 => 0.90f,
            <= 8 => 0.75f,
            <= 16 => 0.60f,
            _ => 0.45f,
        };
    }

    /// <summary>
    /// Converts a contamination solution volume into the visual contamination level. This is the
    /// inverse of the scaling used when reagents are written into the solution, so the visual
    /// level and the actual reagent quantities never drift apart.
    /// </summary>
    public static float GetLevelForVolume(FixedPoint2 volume)
    {
        return Math.Clamp(volume.Float() / ContaminationComponent.VolumeToLevel, 0f, ContaminationComponent.MaxLevel);
    }
}
