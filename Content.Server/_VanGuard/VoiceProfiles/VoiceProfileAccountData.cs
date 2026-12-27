using System.Collections.Generic;
using System.Linq;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     SS14-owned metadata for a saved voice slot.  The audio recipe itself is
///     stored by the TTS service and identified by <see cref="VoiceId"/>.
/// </summary>
public sealed class StoredVoiceProfileSlot
{
    public int Slot { get; set; }
    public string Name { get; set; } = string.Empty;
    public string VoiceId { get; set; } = string.Empty;
    public string BaseSpeaker { get; set; } = string.Empty;
    public string Sex { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

/// <summary>
///     Account-level state serialized into the preference row.  SS14 is the
///     source of truth for slots and the randomization cooldown; TTS only
///     stores recipes and drafts.
/// </summary>
public sealed class VoiceProfileAccountData
{
    public List<StoredVoiceProfileSlot> Slots { get; set; } = new();
    public string? LastRandomizedAt { get; set; }
    public string? DraftVoiceId { get; set; }

    public StoredVoiceProfileSlot? FindSlot(int slot)
        => Slots.FirstOrDefault(item => item.Slot == slot);

    public int LowestFreeSlot(int maxSlots)
    {
        for (var i = 0; i < maxSlots; i++)
        {
            if (FindSlot(i) == null)
                return i;
        }

        return -1;
    }
}

public enum VoiceProfileApiStatus
{
    Ok,
    NotFound,
    Forbidden,
    Unavailable,
}

public sealed class VoiceProfileApiResult<T>
{
    public VoiceProfileApiStatus Status { get; init; }
    public T? Value { get; init; }
    public int StatusCode { get; init; }
    public string? Error { get; init; }

    public bool IsOk => Status == VoiceProfileApiStatus.Ok;
}
