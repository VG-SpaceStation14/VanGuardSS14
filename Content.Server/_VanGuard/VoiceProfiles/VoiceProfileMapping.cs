using System;
using System.Globalization;
using Content.Server.Database;
using Content.Shared._VanGuard.VoiceProfiles;
using DbProfile = Content.Server.Database.Profile;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     Converts between the SS14 database rows and the shared recipe DTO.  The
///     permanent character voice is stored on the character row, while account
///     presets use the voice_profile table.
/// </summary>
public static class VoiceProfileMapping
{
    public static VoiceProfileRecipeData ToRecipe(DbVoiceProfile profile)
    {
        return new VoiceProfileRecipeData
        {
            BaseSpeaker = profile.BaseSpeaker,
            Sex = profile.Sex,
            PitchSemitones = (float) profile.PitchSemitones,
            Tempo = (float) profile.Tempo,
            WarmthDb = (float) profile.WarmthDb,
            BrightnessDb = (float) profile.BrightnessDb,
            ResonanceDb = (float) profile.ResonanceDb,
        };
    }

    public static VoiceProfileRecipeData ToRecipe(DbProfile profile)
    {
        return new VoiceProfileRecipeData
        {
            BaseSpeaker = profile.VoiceBaseSpeaker,
            Sex = profile.VoiceSex,
            PitchSemitones = (float) profile.VoicePitchSemitones,
            Tempo = (float) profile.VoiceTempo,
            WarmthDb = (float) profile.VoiceWarmthDb,
            BrightnessDb = (float) profile.VoiceBrightnessDb,
            ResonanceDb = (float) profile.VoiceResonanceDb,
        };
    }

    public static VoiceProfilePersonalData ToPersonal(DbProfile profile)
    {
        return new VoiceProfilePersonalData
        {
            VoiceId = profile.TTSProfile ?? string.Empty,
            Name = profile.VoiceName,
            Recipe = ToRecipe(profile),
        };
    }

    public static bool HasPersonalRecipe(DbProfile profile)
    {
        return !string.IsNullOrWhiteSpace(profile.TTSProfile)
               && !string.IsNullOrWhiteSpace(profile.VoiceBaseSpeaker)
               && !string.IsNullOrWhiteSpace(profile.VoiceSex)
               && VoiceProfileRecipeRules.IsValid(ToRecipe(profile));
    }

    public static void SetPersonal(DbProfile profile, string voiceId, string name, VoiceProfileRecipeData recipe, DateTime createdAt)
    {
        profile.TTSProfile = voiceId;
        profile.VoiceName = name;
        profile.VoiceBaseSpeaker = recipe.BaseSpeaker;
        profile.VoiceSex = recipe.Sex;
        profile.VoicePitchSemitones = recipe.PitchSemitones;
        profile.VoiceTempo = recipe.Tempo;
        profile.VoiceWarmthDb = recipe.WarmthDb;
        profile.VoiceBrightnessDb = recipe.BrightnessDb;
        profile.VoiceResonanceDb = recipe.ResonanceDb;
        profile.VoiceCreatedAt = createdAt;
    }

    public static void SetPreset(DbVoiceProfile profile, string name, VoiceProfileRecipeData recipe)
    {
        profile.Name = name;
        profile.BaseSpeaker = recipe.BaseSpeaker;
        profile.Sex = recipe.Sex;
        profile.PitchSemitones = recipe.PitchSemitones;
        profile.Tempo = recipe.Tempo;
        profile.WarmthDb = recipe.WarmthDb;
        profile.BrightnessDb = recipe.BrightnessDb;
        profile.ResonanceDb = recipe.ResonanceDb;
    }

}
