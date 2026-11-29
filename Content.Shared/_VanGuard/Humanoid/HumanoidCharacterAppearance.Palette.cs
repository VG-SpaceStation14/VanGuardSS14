using System.Numerics;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Markings.ColoringTypes;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.Humanoid;

public sealed partial class HumanoidCharacterAppearance
{
    private enum HairColorMode : byte
    {
        Analogous,
        Realistic,
        MatchSkin,
    }

    private enum EyeColorMode : byte
    {
        Realistic,
        Natural,
        Predator,
        Dark,
        Robot,
    }

    private enum AccentMode : byte
    {
        Light,
        Dark,
        Mixed,
    }

    private enum HueFamily : byte
    {
        Any,
        Warm,
        Earthy,
        Cool,
    }

    /// <summary>
    ///     Palette rules for a single species.
    /// </summary>
    /// <remarks>
    ///     The ranges only affect randomly generated characters. They never restrict colors that a player can
    ///     choose manually, so the character editor keeps the full range allowed by the species' coloration
    ///     strategy.
    /// </remarks>
    private sealed record SpeciesPaletteRules(
        HairColorMode Hair = HairColorMode.Analogous,
        EyeColorMode Eyes = EyeColorMode.Natural,
        AccentMode Accent = AccentMode.Dark,
        float MinSaturation = 0.15f,
        float MaxSaturation = 0.85f,
        float MinValue = 0.2f,
        float MaxValue = 0.9f,
        HueFamily Hue = HueFamily.Any,
        bool SnoutIsOverlay = false);

    private static readonly SpeciesPaletteRules DefaultExoticRules = new();

    private static readonly SpeciesPaletteRules DefaultRealisticRules = new(
        Hair: HairColorMode.Realistic,
        Eyes: EyeColorMode.Realistic,
        Accent: AccentMode.Dark);

    // Species-specific preferences for random palettes. Species missing from this table fall back to the
    // defaults above, so new species keep working without additional configuration.
    private static readonly Dictionary<string, SpeciesPaletteRules> PaletteRulesBySpecies = new()
    {
        ["Human"] = DefaultRealisticRules,
        ["Dwarf"] = DefaultRealisticRules,
        ["Horror"] = DefaultRealisticRules,
        ["Gingerbread"] = new(
            Hair: HairColorMode.Realistic,
            Eyes: EyeColorMode.Realistic,
            Accent: AccentMode.Light),
        ["Skeleton"] = new(
            Hair: HairColorMode.Realistic,
            Eyes: EyeColorMode.Dark,
            Accent: AccentMode.Dark,
            MinSaturation: 0f,
            MaxSaturation: 0.12f,
            MinValue: 0.7f,
            MaxValue: 1f),
        ["Reptilian"] = new(
            Eyes: EyeColorMode.Predator,
            Accent: AccentMode.Mixed,
            MinSaturation: 0.22f,
            MaxSaturation: 0.8f,
            MinValue: 0.22f,
            MaxValue: 0.85f,
            Hue: HueFamily.Earthy),
        ["Vulpkanin"] = new(
            Eyes: EyeColorMode.Natural,
            Accent: AccentMode.Light,
            MinSaturation: 0.18f,
            MaxSaturation: 0.82f,
            MinValue: 0.22f,
            MaxValue: 0.9f,
            Hue: HueFamily.Warm),
        ["Tajaran"] = new(
            Eyes: EyeColorMode.Natural,
            Accent: AccentMode.Dark,
            MinSaturation: 0.18f,
            MaxSaturation: 0.8f,
            MinValue: 0.2f,
            MaxValue: 0.88f,
            Hue: HueFamily.Warm),
        ["Moth"] = new(
            Eyes: EyeColorMode.Dark,
            Accent: AccentMode.Mixed,
            MinSaturation: 0.1f,
            MaxSaturation: 0.68f,
            MinValue: 0.3f,
            MaxValue: 0.95f,
            Hue: HueFamily.Warm),
        ["Vox"] = new(
            Eyes: EyeColorMode.Predator,
            Accent: AccentMode.Light,
            MinSaturation: 0.2f,
            MaxSaturation: 0.85f,
            MinValue: 0.3f,
            MaxValue: 0.7f),
        ["Arachnid"] = new(
            Eyes: EyeColorMode.Dark,
            Accent: AccentMode.Dark,
            MinSaturation: 0.12f,
            MaxSaturation: 0.78f,
            MinValue: 0.18f,
            MaxValue: 0.82f,
            Hue: HueFamily.Cool),
        ["Diona"] = new(
            Eyes: EyeColorMode.Natural,
            Accent: AccentMode.Mixed,
            MinSaturation: 0.1f,
            MaxSaturation: 0.62f,
            MinValue: 0.25f,
            MaxValue: 0.92f,
            Hue: HueFamily.Earthy),
        ["SlimePerson"] = new(
            Hair: HairColorMode.MatchSkin,
            Eyes: EyeColorMode.Natural,
            Accent: AccentMode.Light,
            MinSaturation: 0.18f,
            MaxSaturation: 0.9f,
            MinValue: 0.35f,
            MaxValue: 0.95f),
        ["Ipc"] = new(
            Eyes: EyeColorMode.Robot,
            Accent: AccentMode.Mixed,
            MinSaturation: 0.12f,
            MaxSaturation: 0.7f,
            MinValue: 0.2f,
            MaxValue: 0.9f,
            SnoutIsOverlay: true),
        ["GhostSpecies"] = new(
            Eyes: EyeColorMode.Natural,
            Accent: AccentMode.Light,
            MinSaturation: 0.15f,
            MaxSaturation: 0.85f,
            MinValue: 0.2f,
            MaxValue: 0.9f),
    };

    private static readonly Color[] NaturalEyeColors =
    [
        Color.Brown,
        Color.SaddleBrown,
        Color.DarkGoldenrod,
        Color.DarkOliveGreen,
        Color.Olive,
        Color.SteelBlue,
        Color.SlateGray,
        Color.Black,
    ];

    private static readonly Color[] PredatorEyeColors =
    [
        Color.Gold,
        Color.DarkGoldenrod,
        Color.Olive,
        Color.DarkOliveGreen,
        Color.Brown,
        Color.FromHex("#B8860B"),
    ];

    private static readonly Color[] DarkEyeColors =
    [
        Color.Black,
        Color.FromHex("#1B1B1B"),
        Color.FromHex("#2B1B12"),
        Color.FromHex("#33251A"),
    ];

    private static readonly Color[] RobotEyeColors =
    [
        Color.Cyan,
        Color.Azure,
        Color.FromHex("#FFB000"),
        Color.Red,
        Color.Lime,
    ];

    private static readonly Color[] NaturalHairColors =
    [
        Color.FromHex("#1A1110"),
        Color.FromHex("#2E1B12"),
        Color.FromHex("#4A2C18"),
        Color.FromHex("#6B4423"),
        Color.FromHex("#8B5A2B"),
        Color.FromHex("#C08A4B"),
        Color.FromHex("#D8B26E"),
        Color.FromHex("#E8CF8E"),
        Color.FromHex("#F0E0B8"),
        Color.FromHex("#8A8A8A"),
        Color.FromHex("#C9C9C9"),
    ];

    /// <summary>
    ///     Picks a natural hair color for species that use realistic coloring. The upstream implementation
    ///     jittered every channel by up to 25%, which could turn blonde into neon pink or green.
    /// </summary>
    private static Color RandomNaturalHairColor(IRobustRandom random)
    {
        static float Jitter(float channel, IRobustRandom random) =>
            Math.Clamp(channel + random.NextFloat(-0.035f, 0.035f), 0f, 1f);

        var color = random.Pick(NaturalHairColors);
        return color
            .WithRed(Jitter(color.R, random))
            .WithGreen(Jitter(color.G, random))
            .WithBlue(Jitter(color.B, random));
    }

    /// <summary>
    ///     Gets the palette rules for a species, falling back to rules based on its coloration flags.
    /// </summary>
    private static SpeciesPaletteRules GetPaletteRules(SpeciesPrototype species, SkinColorationPrototype skinType)
    {
        if (PaletteRulesBySpecies.TryGetValue(species.ID, out var rules))
            return rules;

        return skinType.RealisticColors ? DefaultRealisticRules : DefaultExoticRules;
    }

    /// <summary>
    ///     Generates a coherent palette for a species. The skin color is the base of the palette; hair,
    ///     eye and marking accent colors are derived from it with species-specific rules.
    /// </summary>
    /// <param name="species">Species being generated.</param>
    /// <param name="skinType">Coloration strategy of the species.</param>
    /// <param name="random">Random provider.</param>
    /// <param name="forcedSkin">Skin color to keep instead of generating a new one.</param>
    /// <param name="forcedEye">Eye color to keep instead of generating a new one.</param>
    private static CharacterPalette GetRandomSpeciesPalette(
        SpeciesPrototype species,
        SkinColorationPrototype skinType,
        IRobustRandom random,
        Color? forcedSkin,
        Color? forcedEye)
    {
        var rules = GetPaletteRules(species, skinType);
        var skin = forcedSkin ?? GenerateSkinColor(skinType, rules, random);
        var hair = ClampHairColorToStrategy(GenerateHairColor(skinType, rules, skin, random), skinType, random);
        var eye = forcedEye ?? ClampEyeColorToStrategy(GenerateEyeColor(rules.Eyes, random), skinType);
        var accent = GenerateMarkingAccent(skin, rules.Accent, random);

        return new CharacterPalette(skin, hair, eye, accent);
    }

    private static Color GenerateSkinColor(SkinColorationPrototype skinType, SpeciesPaletteRules rules, IRobustRandom random)
    {
        if (skinType.Strategy.InputType == SkinColorationStrategyInput.Unary)
            return skinType.Strategy.FromUnary(random.NextFloat(0f, 100f));

        var hue = PickHue(rules.Hue, random);
        var saturation = random.NextFloat(rules.MinSaturation, rules.MaxSaturation);
        var value = random.NextFloat(rules.MinValue, rules.MaxValue);
        var candidate = Color.FromHsv(new Vector4(hue, saturation, value, 1f));

        return skinType.Strategy.EnsureVerified(candidate);
    }

    private static float PickHue(HueFamily hue, IRobustRandom random)
    {
        // Keep part of the hue wheel completely open so exotic characters remain possible.
        if (hue == HueFamily.Any || random.Prob(0.45f))
            return random.NextFloat();

        return hue switch
        {
            HueFamily.Warm => random.Prob(0.7f)
                ? random.NextFloat(0f, 0.14f)
                : random.NextFloat(0.94f, 1f),
            HueFamily.Earthy => random.NextFloat(0.06f, 0.32f),
            HueFamily.Cool => random.NextFloat(0.45f, 0.75f),
            _ => random.NextFloat(),
        };
    }

    private static Color GenerateHairColor(
        SkinColorationPrototype skinType,
        SpeciesPaletteRules rules,
        Color skin,
        IRobustRandom random)
    {
        if (rules.Hair == HairColorMode.MatchSkin)
            return skin;

        var skinHsv = Color.ToHsv(skin);
        var hue = Wrap01(skinHsv.X + random.NextFloat(-0.035f, 0.035f));
        var saturation = Math.Clamp(skinHsv.Y * random.NextFloat(0.65f, 1.05f), 0.08f, 0.85f);
        var value = Math.Clamp(skinHsv.Z * random.NextFloat(0.7f, 1.05f) + random.NextFloat(-0.1f, 0.08f), 0.07f, 0.95f);
        var hair = Color.FromHsv(new Vector4(hue, saturation, value, 1f));

        // Fur/hair that is too close to the body color looks like a missing texture.
        if (ColorDistance(hair, skin) < 0.08f)
        {
            value = Math.Clamp(value + (skinHsv.Z > 0.5f ? -0.14f : 0.14f), 0.07f, 0.95f);
            hair = Color.FromHsv(new Vector4(hue, saturation, value, 1f));
        }

        return hair;
    }

    private static Color GenerateEyeColor(EyeColorMode mode, IRobustRandom random)
    {
        return mode switch
        {
            EyeColorMode.Realistic => random.Pick(RealisticEyeColors),
            EyeColorMode.Predator => random.Pick(PredatorEyeColors),
            EyeColorMode.Dark => random.Pick(DarkEyeColors),
            EyeColorMode.Robot => random.Pick(RobotEyeColors),
            _ => random.Pick(NaturalEyeColors),
        };
    }

    /// <summary>
    ///     Generates the color used for the secondary parts of automatic markings: tail tips, inner ears,
    ///     belly patches, stripes, claws and similar details. A single accent per character keeps the
    ///     palette limited while still allowing contrast.
    /// </summary>
    private static Color GenerateMarkingAccent(Color skin, AccentMode mode, IRobustRandom random)
    {
        var lighten = mode == AccentMode.Light || mode == AccentMode.Mixed && random.Prob(0.5f);
        var accent = BuildAccent(skin, lighten, random);

        if (HasSufficientContrast(skin, accent))
            return accent;

        accent = BuildAccent(skin, !lighten, random);
        if (HasSufficientContrast(skin, accent))
            return accent;

        // Extremely light or dark skin can make the generated accent blend in. Pick the opposite end.
        return Color.ToHsv(skin).Z < 0.5f ? Color.WhiteSmoke : Color.Black;
    }

    private static Color BuildAccent(Color skin, bool lighten, IRobustRandom random)
    {
        var hsv = Color.ToHsv(skin);
        var hue = Wrap01(hsv.X + random.NextFloat(-0.02f, 0.02f));
        var saturation = Math.Clamp(hsv.Y * random.NextFloat(0.55f, 0.85f), 0.04f, 0.9f);
        var value = lighten
            ? Math.Clamp(hsv.Z + random.NextFloat(0.18f, 0.32f), 0.08f, 0.97f)
            : Math.Clamp(hsv.Z * random.NextFloat(0.45f, 0.7f), 0.03f, 0.92f);

        return Color.FromHsv(new Vector4(hue, saturation, value, 1f));
    }

    private static bool HasSufficientContrast(Color a, Color b)
    {
        var first = Color.ToHsv(a);
        var second = Color.ToHsv(b);
        return Math.Abs(first.Z - second.Z) + Math.Abs(first.Y - second.Y) * 0.5f >= 0.12f;
    }

    private static float ColorDistance(Color a, Color b)
    {
        var red = a.R - b.R;
        var green = a.G - b.G;
        var blue = a.B - b.B;
        return MathF.Sqrt(red * red + green * green + blue * blue);
    }

    private static float Wrap01(float value) => value - MathF.Floor(value);

    /// <summary>
    ///     Returns the effective random-selection weight of a marking.
    /// </summary>
    private static float GetMarkingRandomWeight(MarkingPrototype prototype)
    {
        // Sponsor-only markings are stripped by profile validation for regular players, so they
        // must not be selected by a randomizer that has no sponsor information.
        if (prototype.SponsorOnly)
            return 0f;

        // Medical dressings are not a natural part of a randomly generated appearance. They stay
        // available for manual selection, but should almost never appear on a random character.
        if (prototype.ID.StartsWith("Gauze", StringComparison.Ordinal))
            return prototype.RandomWeight * 0.05f;

        return prototype.RandomWeight;
    }

    /// <summary>
    ///     Builds the colors of a randomized marking's layers. Layers that define their own coloring keep
    ///     their vanilla colors; layers that fall back to the skin color use the character palette instead
    ///     of picking an unrelated hair or eye color for each sprite.
    /// </summary>
    private static List<Color> GetRandomizedMarkingColors(
        MarkingPrototype prototype,
        HumanoidVisualLayers layer,
        CharacterPalette palette,
        SpeciesPaletteRules rules,
        List<Marking> otherMarkings)
    {
        var colors = new List<Color>(prototype.Sprites.Count);

        for (var i = 0; i < prototype.Sprites.Count; i++)
        {
            var sprite = prototype.Sprites[i];
            var coloring = ResolveLayerColoring(prototype, sprite);

            if (IsAutomaticColoring(coloring))
            {
                colors.Add(GetAutomaticMarkingColor(layer, i, coloring, palette, rules));
                continue;
            }

            colors.Add(coloring.GetColor(palette.SkinColor, palette.EyeColor, otherMarkings));
        }

        return colors;
    }

    private static LayerColoringDefinition ResolveLayerColoring(MarkingPrototype prototype, MarkingLayerData sprite)
    {
        if (sprite.Coloring != null)
            return sprite.Coloring;

#pragma warning disable CS0618 // Deprecated per-marking layer coloring is still read by MarkingColoring.
        if (prototype.Coloring.Layers != null &&
            prototype.Coloring.Layers.TryGetValue(sprite.GetLayerStateId(), out var layerColoring))
        {
            return layerColoring;
        }
#pragma warning restore CS0618

        return prototype.Coloring.Default;
    }

    /// <summary>
    ///     Returns true when a layer has no explicit coloring and would normally be filled with the skin color.
    /// </summary>
    private static bool IsAutomaticColoring(LayerColoringDefinition coloring)
    {
        if (coloring.Type != null)
            return false;

        if (coloring.FallbackTypes.Count == 0)
            return true;

        return coloring.FallbackTypes.Count == 1 && coloring.FallbackTypes[0] is SkinColoring;
    }

    private static Color GetAutomaticMarkingColor(
        HumanoidVisualLayers layer,
        int layerIndex,
        LayerColoringDefinition coloring,
        CharacterPalette palette,
        SpeciesPaletteRules rules)
    {
        // Undergarments have their own fallback color and should not inherit body markings.
        if (layer is HumanoidVisualLayers.UndergarmentTop or HumanoidVisualLayers.UndergarmentBottom)
            return coloring.FallbackColor;

        // The first layer of a body part (a tail, an ear, a horn, a snout) is part of the body itself.
        // Following layers are usually tips, inner ears or secondary surfaces and get the palette accent.
        if (layerIndex == 0 &&
            IsBodyPartLayer(layer) &&
            !(layer == HumanoidVisualLayers.Snout && rules.SnoutIsOverlay))
        {
            return palette.SkinColor;
        }

        return palette.MarkingAccent;
    }

    private static bool IsBodyPartLayer(HumanoidVisualLayers layer)
    {
        return layer is HumanoidVisualLayers.Tail
            or HumanoidVisualLayers.HeadTop
            or HumanoidVisualLayers.HeadSide
            or HumanoidVisualLayers.Snout;
    }
}
