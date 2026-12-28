using System;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.VoiceProfiles;

/// <summary>
///     Client-side description of the parameters that make up a voice recipe.
///     The recipe is owned and stored by SS14; TTS resolves it by voice id.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceProfileRecipeData
{
    public string BaseSpeaker = string.Empty;
    public string Sex = string.Empty;
    public float PitchSemitones;
    public float Tempo = 1f;
    public float WarmthDb;
    public float BrightnessDb;
    public float ResonanceDb;
}

[Serializable, NetSerializable]
public sealed class VoiceProfilePersonalData
{
    public string VoiceId = string.Empty;
    public string Name = string.Empty;
    public VoiceProfileRecipeData Recipe = new();
}

[Serializable, NetSerializable]
public sealed class VoiceProfileSlotData
{
    public int Slot;
    public string Name = string.Empty;
    public string VoiceId = string.Empty;
    public string Sex = string.Empty;
}

public enum VoiceProfileError : byte
{
    None = 0,
    TtsDisabled,
    Cooldown,
    QuotaExceeded,
    SlotOutOfRange,
    NotSponsored,
    TtsUnavailable,
    InvalidRecipe,
    ProfileNotFound,
    SlotNotFound,
    NotOwner,
    InvalidName,
    StorageUnavailable,
    SexMismatch,
    PersonalNotFound,
    PresetNotFound,
    InvalidVoiceType,
}

/// <summary>
///     Full state pushed to the client after a state request or a voice
///     operation.  SS14 owns the permanent character voice and the account
///     preset library; TTS only resolves recipes by voice id.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceProfileStateEvent : EntityEventArgs
{
    public bool Enabled;
    public bool FineTuning;
    public int MaxSlots;
    public int UsedSlots;
    public int CooldownSeconds;
    public VoiceProfilePersonalData? Personal;
    public VoiceProfileSlotData[] Slots = [];
    public VoiceProfileError Error;
    public string SavedVoiceId = string.Empty;
    public int SavedSlot = -1;
}

[Serializable, NetSerializable]
public sealed class RequestVoiceProfileStateEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public sealed class RandomizeVoiceProfileEvent : EntityEventArgs
{
    /// <summary>
    ///     Optional requested voice sex.  The server still validates it against
    ///     the character's fixed sex; neutral characters may request either.
    /// </summary>
    public string Sex = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ConfigureVoiceProfileEvent : EntityEventArgs
{
    public VoiceProfileRecipeData Recipe = new();
}

[Serializable, NetSerializable]
public sealed class SaveVoiceProfilePresetEvent : EntityEventArgs
{
    public int Slot = -1;

    /// <summary>
    ///     Existing legacy voice type selected in the preset UI.  The server
    ///     converts it into the saved preset recipe, so the choice directly
    ///     affects the synthesis result.
    /// </summary>
    public string LegacyVoiceId = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ApplyVoiceProfilePresetEvent : EntityEventArgs
{
    public int Slot;
}

[Serializable, NetSerializable]
public sealed class RenameVoiceProfilePresetEvent : EntityEventArgs
{
    public int Slot;
    public string Name = string.Empty;
}

[Serializable, NetSerializable]
public sealed class DeleteVoiceProfilePresetEvent : EntityEventArgs
{
    public int Slot;
}

public static class VoiceProfileIds
{
    public const string PersonalPrefix = "pv_";
    public const string PresetPrefix = "vp_";
    public const string LegacyDraftPrefix = "vd_";

    public static bool IsProfile(string? id)
    {
        return id != null
               && (id.StartsWith(PersonalPrefix, StringComparison.Ordinal)
                   || id.StartsWith(PresetPrefix, StringComparison.Ordinal)
                   || id.StartsWith(LegacyDraftPrefix, StringComparison.Ordinal));
    }

    public static bool IsPersonal(string? id)
        => id != null && id.StartsWith(PersonalPrefix, StringComparison.Ordinal);

    public static bool IsPreset(string? id)
        => id != null && id.StartsWith(PresetPrefix, StringComparison.Ordinal);
}
