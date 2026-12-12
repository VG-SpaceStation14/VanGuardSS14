using System.Linq;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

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
}
