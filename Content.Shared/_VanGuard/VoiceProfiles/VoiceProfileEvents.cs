using System;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.VoiceProfiles;

/// <summary>
///     Client-side description of the parameters that make up a voice recipe.
///     The recipe itself lives in TTS; SS14 stores this only as a UI cache /
///     draft description.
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
    public string BaseSpeaker = string.Empty;
    public string Sex = string.Empty;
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
}

/// <summary>
///     Full state pushed to the client after a state request or a profile
///     operation.  Slots and cooldowns are owned by SS14; the draft recipe is a
///     copy of the TTS draft returned for editing.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceProfileStateEvent : EntityEventArgs
{
    public bool Enabled;
    public bool FineTuning;
    public int MaxSlots;
    public int UsedSlots;
    public int CooldownSeconds;
    public string DraftVoiceId = string.Empty;
    public VoiceProfileRecipeData? DraftRecipe;
    public VoiceProfileSlotData[] Slots = [];
    public string[] BaseVoices = [];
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
    public int Slot;
    public string Name = string.Empty;
    public bool Replace;
}

[Serializable, NetSerializable]
public sealed class RenameVoiceProfileSlotEvent : EntityEventArgs
{
    public int Slot;
    public string Name = string.Empty;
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
