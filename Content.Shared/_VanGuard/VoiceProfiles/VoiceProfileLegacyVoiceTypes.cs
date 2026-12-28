using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.Shared._VanGuard.VoiceProfiles;

/// <summary>
///     One of the legacy TTS voice types offered by the sponsor preset UI.
///     The ID is an existing <c>ttsVoice</c> prototype id; no new voices are
///     defined here.  Base speaker and pitch are the recipe equivalent of the
///     same legacy speaker/pitch pair used by the TTS service.
/// </summary>
public readonly record struct VoiceProfileLegacyVoiceType(
    string Id,
    string BaseSpeaker,
    string Sex,
    float PitchSemitones);

/// <summary>
///     The 25 legacy Silero voice types, ordered as the older voice list.
///     This is the single client/server map used by the preset selector and by
///     the server when it converts the selected type into a recipe.
/// </summary>
public static class VoiceProfileLegacyVoiceTypes
{
    private static readonly VoiceProfileLegacyVoiceType[] Types =
    {
        Make("AidarDeep", "aidar", "Male", 0.94f),
        Make("AidarLow", "aidar", "Male", 0.97f),
        Make("Aidar", "aidar", "Male", 1f),
        Make("AidarHigh", "aidar", "Male", 1.06f),
        Make("AidarVeryHigh", "aidar", "Male", 1.12f),

        Make("EugeneDeep", "eugene", "Male", 0.94f),
        Make("EugeneLow", "eugene", "Male", 0.97f),
        Make("Eugene", "eugene", "Male", 1f),
        Make("EugeneHigh", "eugene", "Male", 1.06f),
        Make("EugeneVeryHigh", "eugene", "Male", 1.12f),

        Make("BayaDeep", "baya", "Female", 0.88f),
        Make("BayaLow", "baya", "Female", 0.94f),
        Make("Baya", "baya", "Female", 1f),
        Make("BayaHigh", "baya", "Female", 1.06f),
        Make("BayaVeryHigh", "baya", "Female", 1.12f),

        Make("KseniyaDeep", "kseniya", "Female", 0.88f),
        Make("KseniyaLow", "kseniya", "Female", 0.94f),
        Make("Kseniya", "kseniya", "Female", 1f),
        Make("KseniyaHigh", "kseniya", "Female", 1.06f),
        Make("KseniyaVeryHigh", "kseniya", "Female", 1.12f),

        Make("XeniaDeep", "xenia", "Female", 0.88f),
        Make("XeniaLow", "xenia", "Female", 0.94f),
        Make("Xenia", "xenia", "Female", 1f),
        Make("XeniaHigh", "xenia", "Female", 1.06f),
        Make("XeniaVeryHigh", "xenia", "Female", 1.12f),
    };

    public static IReadOnlyList<VoiceProfileLegacyVoiceType> All => Types;

    public static IEnumerable<VoiceProfileLegacyVoiceType> ForSex(string sex)
        => Types.Where(type => type.Sex == sex);

    public static bool TryGet(string? id, out VoiceProfileLegacyVoiceType type)
    {
        if (!string.IsNullOrEmpty(id))
        {
            foreach (var candidate in Types)
            {
                if (string.Equals(candidate.Id, id, StringComparison.Ordinal))
                {
                    type = candidate;
                    return true;
                }
            }
        }

        type = default;
        return false;
    }

    private static VoiceProfileLegacyVoiceType Make(string id, string baseSpeaker, string sex, float pitchFactor)
    {
        var semitones = MathF.Round(12f * MathF.Log2(pitchFactor), 3);
        return new VoiceProfileLegacyVoiceType(id, baseSpeaker, sex, semitones);
    }
}
