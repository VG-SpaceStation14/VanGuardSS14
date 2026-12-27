using System;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.VoiceProfiles;

/// <summary>
///     Client-side description of the parameters that make up a voice recipe.
///     The recipe is stored by SS14; TTS only receives it for synthesis.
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
public sealed class VoiceProfileSlotData
{
    public int Slot;
    public string Name = string.Empty;
    public string VoiceId = string.Empty;
    public string Sex = string.Empty;
}

[Serializable, NetSerializable]
public sealed class VoiceProfileDraftData
{
    public string VoiceId = string.Empty;
    public string Name = string.Empty;
    public VoiceProfileRecipeData Recipe = new();
}

public enum VoiceProfileError : byte
{
    None = 0,
    TtsDisabled,
    Cooldown,
    NoDraft,
    DraftExpired,
    QuotaExceeded,
    SlotOutOfRange,
    SlotOccupied,
    NotSponsored,
    TtsUnavailable,
    InvalidRecipe,
    ProfileNotFound,
    SlotNotFound,
    NotOwner,
    InvalidName,
    StorageUnavailable,
    SexMismatch,
    DraftLimitReached,
}

/// <summary>
///     Full state pushed to the client after a state request or a profile
///     operation.  Slots, recipes, drafts and cooldowns are owned by SS14.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceProfileStateEvent : EntityEventArgs
{
    public bool Enabled;
    public bool FineTuning;
    public int MaxSlots;
    public int UsedSlots;
    public int CooldownSeconds;
    public int MaxDrafts;
    public VoiceProfileDraftData[] Drafts = [];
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
    public string Sex = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ConfigureVoiceProfileDraftEvent : EntityEventArgs
{
    public string DraftVoiceId = string.Empty;
    public VoiceProfileRecipeData Recipe = new();
}

[Serializable, NetSerializable]
public sealed class BeginEditVoiceProfileSlotEvent : EntityEventArgs
{
    public int Slot;
}

[Serializable, NetSerializable]
public sealed class SaveVoiceProfileEvent : EntityEventArgs
{
    public string DraftVoiceId = string.Empty;
    public int Slot;
    public bool Replace;
}

[Serializable, NetSerializable]
public sealed class DiscardVoiceProfileDraftEvent : EntityEventArgs
{
    public string DraftVoiceId = string.Empty;
}

[Serializable, NetSerializable]
public sealed class DeleteVoiceProfileSlotEvent : EntityEventArgs
{
    public int Slot;
}

public static class VoiceProfileIds
{
    public static bool IsProfile(string? id)
    {
        return id != null
               && (id.StartsWith("vp_", StringComparison.Ordinal)
                   || id.StartsWith("vd_", StringComparison.Ordinal));
    }
}
