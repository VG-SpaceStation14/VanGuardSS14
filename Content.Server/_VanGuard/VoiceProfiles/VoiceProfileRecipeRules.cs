using System;
using System.Linq;
using Content.Shared._VanGuard.VoiceProfiles;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     Validates the recipe fields accepted from clients and stored in the main
///     SS14 database.  TTS validates again, but SS14 must not persist impossible
///     or out-of-range voices.
/// </summary>
public static class VoiceProfileRecipeRules
{
    public const float PitchMin = -3f;
    public const float PitchMax = 3f;
    public const float TempoMin = 0.92f;
    public const float TempoMax = 1.08f;
    public const float EqMin = -4f;
    public const float EqMax = 4f;
    public const float ResonanceMin = -3f;
    public const float ResonanceMax = 3f;
    public const float DefaultTempo = 1f;

    public static bool IsValid(VoiceProfileRecipeData? recipe)
    {
        if (recipe == null)
            return false;

        if (!VoiceProfilePolicy.BaseSpeakers.Contains(recipe.BaseSpeaker))
            return false;

        if (recipe.Sex is not ("Male" or "Female"))
            return false;

        if (!string.Equals(VoiceProfilePolicy.SexForSpeaker(recipe.BaseSpeaker), recipe.Sex, StringComparison.Ordinal))
            return false;

        return float.IsFinite(recipe.PitchSemitones) && recipe.PitchSemitones is >= PitchMin and <= PitchMax
               && float.IsFinite(recipe.Tempo) && recipe.Tempo is >= TempoMin and <= TempoMax
               && float.IsFinite(recipe.WarmthDb) && recipe.WarmthDb is >= EqMin and <= EqMax
               && float.IsFinite(recipe.BrightnessDb) && recipe.BrightnessDb is >= EqMin and <= EqMax
               && float.IsFinite(recipe.ResonanceDb) && recipe.ResonanceDb is >= ResonanceMin and <= ResonanceMax;
    }

    public static VoiceProfileRecipeData Clone(VoiceProfileRecipeData source)
    {
        return new VoiceProfileRecipeData
        {
            BaseSpeaker = source.BaseSpeaker,
            Sex = source.Sex,
            PitchSemitones = source.PitchSemitones,
            Tempo = source.Tempo,
            WarmthDb = source.WarmthDb,
            BrightnessDb = source.BrightnessDb,
            ResonanceDb = source.ResonanceDb,
        };
    }
}
