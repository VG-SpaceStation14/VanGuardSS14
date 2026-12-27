using System;
using System.Linq;
using Content.Shared._VanGuard.VoiceProfiles;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     SS14-side random voice generator.  Voice storage and randomization no
///     longer depend on VanGuard.TTS being online.
/// </summary>
public static class VoiceProfileRandomizer
{
    private static readonly (float Value, int Weight)[] PitchBins =
    {
        (-3f, 1), (-2f, 2), (-1f, 3), (0f, 4), (1f, 3), (2f, 2), (3f, 1),
    };

    private static readonly (float Value, int Weight)[] TempoBins =
    {
        (0.94f, 2), (0.97f, 3), (1f, 4), (1.03f, 3), (1.06f, 2),
    };

    private static readonly (float Value, int Weight)[] WarmthBins =
    {
        (-3f, 2), (-1.5f, 3), (0f, 4), (1.5f, 3), (3f, 2),
    };

    private static readonly (float Value, int Weight)[] BrightnessBins =
    {
        (-3f, 2), (-1.5f, 3), (0f, 4), (1.5f, 3), (3f, 2),
    };

    private static readonly (float Value, int Weight)[] ResonanceBins =
    {
        (-2f, 2), (0f, 5), (2f, 2),
    };

    public static VoiceProfileRecipeData RandomRecipe(string sex, Random rng)
    {
        if (sex is not ("Male" or "Female"))
            throw new ArgumentOutOfRangeException(nameof(sex), sex, "Unsupported voice sex");

        var bases = VoiceProfilePolicy.BaseSpeakers
            .Where(speaker => VoiceProfilePolicy.SexForSpeaker(speaker) == sex)
            .ToArray();

        var pitch = Pick(rng, PitchBins);
        var tempo = Pick(rng, TempoBins);
        var warmth = Pick(rng, WarmthBins);
        var brightness = Pick(rng, BrightnessBins);
        var resonance = Pick(rng, ResonanceBins);

        // Keep extreme pitch away from extreme high-band boosts.
        if (pitch >= 2f)
        {
            brightness = Math.Min(brightness, 1.5f);
            resonance = Math.Min(resonance, 0f);
        }
        else if (pitch <= -2f)
        {
            warmth = Math.Min(warmth, 1.5f);
            brightness = Math.Max(brightness, -1.5f);
        }

        // A fully neutral roll would look identical to the base speaker.
        if (pitch == 0f && tempo == 1f && warmth == 0f && brightness == 0f && resonance == 0f)
            pitch = rng.Next(2) == 0 ? -1f : 1f;

        return new VoiceProfileRecipeData
        {
            BaseSpeaker = bases[rng.Next(bases.Length)],
            Sex = sex,
            PitchSemitones = pitch,
            Tempo = tempo,
            WarmthDb = warmth,
            BrightnessDb = brightness,
            ResonanceDb = resonance,
        };
    }

    private static float Pick(Random rng, (float Value, int Weight)[] bins)
    {
        var total = bins.Sum(bin => bin.Weight);
        var pick = rng.Next(total);
        foreach (var (value, weight) in bins)
        {
            if (pick < weight)
                return value;
            pick -= weight;
        }

        return bins[^1].Value;
    }
}
