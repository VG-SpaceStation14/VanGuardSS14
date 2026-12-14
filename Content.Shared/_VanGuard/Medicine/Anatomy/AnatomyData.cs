using System.Linq;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     Human readable condition class of a body part, shared by every diagnostic view.
/// </summary>
public enum AnatomyCondition : byte
{
    Missing,
    Healthy,
    Light,
    Moderate,
    Severe,
    Critical,
}

/// <summary>
///     Pure helpers shared by server systems and client widgets.
/// </summary>
public static class AnatomyData
{
    /// <summary>
    ///     Returns a copy of <paramref name="source"/> containing only localized damage types.
    /// </summary>
    public static DamageSpecifier FilterLocalized(DamageSpecifier source, AnatomyProfilePrototype? profile)
    {
        var result = new DamageSpecifier();
        if (profile == null)
            return result;

        foreach (var (type, value) in source.DamageDict)
        {
            if (value == 0 || !profile.LocalizedTypes.Contains(type))
                continue;

            result.DamageDict[type] = value;
        }

        return result;
    }

    /// <summary>
    ///     Scales only localized damage types, leaving systemic damage untouched.
    /// </summary>
    public static DamageSpecifier ScaleLocalized(
        DamageSpecifier source,
        AnatomyProfilePrototype? profile,
        float multiplier)
    {
        if (profile == null || multiplier == 1f)
            return source;

        var result = new DamageSpecifier();
        foreach (var (type, value) in source.DamageDict)
        {
            result.DamageDict[type] = profile.LocalizedTypes.Contains(type)
                ? value * multiplier
                : value;
        }

        return result;
    }

    /// <summary>
    ///     Clamps every damage type of a specifier to be non-negative.
    /// </summary>
    public static void ClampNonNegative(DamageSpecifier damage)
    {
        foreach (var type in damage.DamageDict.Keys.ToArray())
        {
            if (damage.DamageDict[type] < 0)
                damage.DamageDict[type] = 0;
        }
    }

    /// <summary>
    ///     Returns true when the specifier contains at least one localized damage type.
    /// </summary>
    public static bool HasLocalized(DamageSpecifier damage, AnatomyProfilePrototype? profile)
    {
        if (profile == null)
            return false;

        foreach (var (type, value) in damage.DamageDict)
        {
            if (value > 0 && profile.LocalizedTypes.Contains(type))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Returns the damage group a type belongs to, if the prototype manager knows it.
    /// </summary>
    public static bool IsLocalizedType(ProtoId<DamageTypePrototype> type, AnatomyProfilePrototype? profile)
    {
        return profile != null && profile.LocalizedTypes.Contains(type);
    }

    /// <summary>
    ///     Classifies a part by the same integrity ratio the damage doll uses, with an explicit
    ///     missing state for detached parts.
    /// </summary>
    public static AnatomyCondition GetCondition(bool present, float integrity, float maxIntegrity)
    {
        if (!present)
            return AnatomyCondition.Missing;

        if (maxIntegrity <= 0f)
            return AnatomyCondition.Critical;

        var ratio = Math.Clamp(integrity / maxIntegrity, 0f, 1f);
        if (ratio >= 0.999f)
            return AnatomyCondition.Healthy;
        if (ratio > 0.75f)
            return AnatomyCondition.Light;
        if (ratio > 0.5f)
            return AnatomyCondition.Moderate;
        if (ratio > 0.25f)
            return AnatomyCondition.Severe;

        return AnatomyCondition.Critical;
    }

    public static LocId GetConditionLoc(AnatomyCondition condition)
    {
        return condition switch
        {
            AnatomyCondition.Missing => "vg-anatomy-status-missing",
            AnatomyCondition.Healthy => "vg-anatomy-status-ok",
            AnatomyCondition.Light => "vg-anatomy-status-light",
            AnatomyCondition.Moderate => "vg-anatomy-status-moderate",
            AnatomyCondition.Severe => "vg-anatomy-status-severe",
            _ => "vg-anatomy-status-critical",
        };
    }

    public static Color GetConditionColor(AnatomyCondition condition)
    {
        return condition switch
        {
            AnatomyCondition.Missing => Color.FromHex("#ef4444"),
            AnatomyCondition.Healthy => Color.FromHex("#22c55e"),
            AnatomyCondition.Light => Color.FromHex("#eab308"),
            AnatomyCondition.Moderate => Color.FromHex("#f97316"),
            AnatomyCondition.Severe => Color.FromHex("#dc2626"),
            _ => Color.FromHex("#b91c1c"),
        };
    }
}
