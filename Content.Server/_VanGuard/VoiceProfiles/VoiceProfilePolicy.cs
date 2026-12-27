using System;
using Content.Server._VanGuard.Sponsors;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     SS14-side policy for the new voice profile benefit.  The sponsor tier and
///     its existing character-slot bonuses remain the source of truth; this
///     class only maps them to voice-specific capabilities.
/// </summary>
public static class VoiceProfilePolicy
{
    public static readonly string[] BaseSpeakers = ["aidar", "eugene", "baya", "kseniya", "xenia"];

    public static int GetSlots(int tier)
    {
        // Reuse the established 0/2/5/10 sponsor mapping.  This is a new
        // benefit, but it is intentionally kept in one place instead of
        // inventing a second sponsor progression system.
        return DiscordSponsorManager.GetExtraSlotsForTier(tier);
    }

    public static bool CanFineTune(int tier) => tier >= 1;

    public static bool CanUseSponsorOnlyVoice(int tier) => tier >= 1;

    /// <summary>
    /// A new saved profile needs a free slot inside the current limit.
    /// </summary>
    public static bool CanCreateSlot(int usedSlots, int maxSlots)
        => usedSlots < maxSlots;

    /// <summary>
    /// Replacing an existing slot does not increase the number of saved
    /// profiles.  It is blocked only after a downgrade left the account above
    /// its current limit; use and delete remain available.
    /// </summary>
    public static bool CanReplaceSlot(int usedSlots, int maxSlots)
        => usedSlots <= maxSlots;

    public static string SexForSpeaker(string speaker)
    {
        return speaker switch
        {
            "aidar" or "eugene" => "Male",
            "baya" or "kseniya" or "xenia" => "Female",
            _ => throw new ArgumentOutOfRangeException(nameof(speaker), speaker, "Unknown base speaker"),
        };
    }
}
