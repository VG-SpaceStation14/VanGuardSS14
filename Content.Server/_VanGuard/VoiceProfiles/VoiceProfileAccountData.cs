using System.Collections.Generic;
using System.Linq;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     SS14-owned metadata for a saved voice slot.  The recipe itself is stored
///     in the main SS14 database and identified by <see cref="VoiceId"/>.
/// </summary>
public sealed class StoredVoiceProfileSlot
{
    public int Slot { get; set; }
    public string VoiceId { get; set; } = string.Empty;
}

/// <summary>
///     Account-level state serialized into the preference row.  SS14 is the
///     source of truth for slots, recipes, drafts and the randomization cooldown.
/// </summary>
public sealed class VoiceProfileAccountData
{
    public List<StoredVoiceProfileSlot> Slots { get; set; } = new();
    public string? LastRandomizedAt { get; set; }

    /// <summary>
    ///     Temporary voice cards in newest-first order.  The old single
    ///     <see cref="DraftVoiceId"/> field is migrated on load.
    /// </summary>
    public List<string> DraftVoiceIds { get; set; } = new();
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
