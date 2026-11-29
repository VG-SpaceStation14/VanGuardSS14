using System.Linq;
using Content.Shared.Body;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Shared.Humanoid;

public sealed partial class HumanoidCharacterAppearance
{
    /// <summary>
    ///     Stores 3 colours as character skin tone, hair tone, and eye tone.
    /// </summary>
    // VG-Tweak Start: the randomly generated palette also carries one coherent marking accent.
    private record CharacterPalette(Color SkinColor, Color HairColor, Color EyeColor, Color MarkingAccent);
    // VG-Tweak End

    # region Palettes

    // VG-Tweak Start: the upstream complementary palette generator was replaced by the species-aware
    // generator in _VanGuard/Humanoid/HumanoidCharacterAppearance.Palette.cs. The clamping helpers below
    // are still used by the new generator to preserve the species' coloration flags.
    // VG-Tweak End

    /// <summary>
    ///     Clamps a hair color to a <see cref="SkinColorationPrototype"/> strategy.
    /// </summary>
    private static Color ClampHairColorToStrategy(Color color, SkinColorationPrototype skinType, IRobustRandom random)

    {
        // VG-Tweak Start: use a curated natural hair palette with a small jitter instead of
        // randomizing every channel by up to 25%; the old jitter produced neon pink and green hair.
        if (skinType.RealisticColors)
            color = RandomNaturalHairColor(random);
        // VG-Tweak End

        if (skinType.SquashEyeHairColors)
            color = skinType.Strategy.ClosestSkinColor(color);

        return color;
    }

    /// <summary>
    ///     Clamps an eye color to a <see cref="SkinColorationPrototype"/> strategy.
    /// </summary>

    private static Color ClampEyeColorToStrategy(Color color, SkinColorationPrototype skinType)
    {
        var random = IoCManager.Resolve<IRobustRandom>();

        if (skinType.RealisticColors && !RealisticEyeColors.Contains(color))
            color = random.Pick(RealisticEyeColors);

        if (skinType.SquashEyeHairColors)
            color = skinType.Strategy.EnsureVerified(color);

        return color;
    }

    #endregion
    #region Markings

    // TODO refactor how markings work completely so this isnt such a behemoth

    /// <summary>
    ///     Generates random colored markings for a specified character, respecting species and sex.
    /// </summary>
    /// <param name="species">Species of the character.</param>
    /// <param name="sex">Sex of the character.</param>
    /// <param name="palette">Palette used to color markings.</param>
    /// <returns>A dictionary of organs to their corresponding visual layers, and the markings corresponding to those visual layers.</returns>
    private static Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> RandomizeMarkings(SpeciesPrototype species, Sex sex, CharacterPalette palette, IPrototypeManager protoMan, IRobustRandom random)
    {
        var markingManager = IoCManager.Resolve<MarkingManager>();
        var markingData = markingManager.GetMarkingData(species);
        // VG-Tweak Start: pass species palette rules down to marking coloring.
        var rules = GetPaletteRules(species, protoMan.Index(species.SkinColoration));
        // VG-Tweak End

        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings = new();

        foreach (var (organ, organData) in markingData)
        {
            // if this is an organ with no markings (heart, stomach, etc)
            if (!protoMan.TryIndex(organData.Group, out var groupProto))
                continue;

            Dictionary<HumanoidVisualLayers, List<Marking>> layerMarkings = new();
            foreach (var layer in organData.Layers)
            {
                var allMarkings = markingManager.MarkingsByLayerAndGroupAndSex(layer, organData.Group, sex);

                if (allMarkings.Count == 0)
                    continue;

                var layerLimits = groupProto.Limits.GetValueOrDefault(layer);
                if (layerLimits is null || layerLimits.Limit <= 0)
                    continue;

                layerMarkings.Add(layer, PickLayerRandomMarkings(layer, layerLimits, allMarkings, palette, rules, random));
            }
            markings.Add(organ, layerMarkings);
        }
        return markings;
    }

    /// <summary>
    ///     Generates a list of random coloured markings for a <see cref="HumanoidVisualLayers"/> layer,
    ///     with respect to the layer and marking weights and marking limits.
    /// </summary>
    /// <param name="allMarkings">A list of all markings for the layer.</param>
    /// <param name="palette">A list of colors to choose from for the markings.</param>
    /// <returns>A list of markings for the desired layer.</returns>
    private static List<Marking> PickLayerRandomMarkings(HumanoidVisualLayers layer, MarkingsLimits? layerLimits, IReadOnlyDictionary<string, MarkingPrototype> allMarkings, CharacterPalette palette, SpeciesPaletteRules rules, IRobustRandom random)
    {
        if (layerLimits is null)
            return new();

        if (layer == HumanoidVisualLayers.Hair ||
            layer == HumanoidVisualLayers.FacialHair)
        {
            /* TODO: we should log an error here if using default, but Humanoid is full of static methods so we cant use sawmill until thats fixed
            if (!palette.ContainsKey(HairColorKey))
                sawmill.Error($"Palette for {layer} contains no HairColorKey, using default colour");
            */

            return PickHairsRandomMarking(layer, layerLimits, allMarkings, palette.HairColor, random);
        }

        var layerWeight = layerLimits.Weight;
        var pool = allMarkings.ToDictionary();

        List<Marking> outMarkings = new();

        for (var i = 0; i < layerLimits.Limit; i++)
        {
            // just in case there are somehow more points than markings
            if (pool.Count == 0)
                break;

            // VG-Tweak Start: required layers (tails, ears, wings, ...) always get a random variant
            // instead of falling back to the first default marking most of the time.
            if (!layerLimits.Required && !random.Prob(layerWeight))
                continue;
            // VG-Tweak End

            var randomMarking = PickWeightedMarkingId(pool, random);

            if (randomMarking is null || !pool.Remove(randomMarking, out var protoToAdd))
                continue;

            // VG-Tweak Start: use the character palette for automatic marking colors instead of
            // independently picking the hair or eye color for every sprite layer.
            var colors = GetRandomizedMarkingColors(protoToAdd, layer, palette, rules, outMarkings);
            // VG-Tweak End

            outMarkings.Add(new Marking(protoToAdd, colors));
        }
        return outMarkings;
    }

    /// <summary>
    ///     Picks a random marking for a <see cref="HumanoidVisualLayers.Hair"/> or <see cref="HumanoidVisualLayers.FacialHair"/> layer.
    ///     These layers are handled differently to other markings, so we need unique behaviour for them.
    /// </summary>
    /// <returns>A list of markings for the <see cref="HumanoidVisualLayers"/>.</returns>
    private static List<Marking> PickHairsRandomMarking(HumanoidVisualLayers layer, MarkingsLimits layerLimits, IReadOnlyDictionary<string, MarkingPrototype> allMarkings, Color color, IRobustRandom random)
    {
        if (allMarkings.Count == 0 || !random.Prob(layerLimits.Weight))
            return new();

        var hairId = PickWeightedMarkingId(allMarkings, random);
        if (hairId is null || !allMarkings.TryGetValue(hairId, out var hairProto))
            return new();

        if (allMarkings.TryGetValue(hairProto.ID, out var hairMarking))
            return new List<Marking> { hairMarking.AsMarking().WithColor(color) };

        var protoMan = IoCManager.Resolve<IPrototypeManager>();
        var defaultHair = layer switch
        {
            HumanoidVisualLayers.FacialHair => HairStyles.DefaultFacialHairStyle,
            _ => HairStyles.DefaultHairStyle,
        };

        var defaultHairProto = protoMan.Index(defaultHair);
        return new List<Marking> { new Marking(defaultHair, defaultHairProto.Sprites.Count).WithColor(color) };
    }

    /// <summary>
    ///     Uses <see cref="MarkingPrototype"/> weights to pick a random marking from a provided dictionary.
    /// </summary>
    /// <returns>The string ID of the chosen <see cref="MarkingPrototype"/>.</returns>
    private static string? PickWeightedMarkingId(IReadOnlyDictionary<string, MarkingPrototype> markings, IRobustRandom random)
    {
        if (markings.Count == 0)
            return null;

        // VG-Tweak Start: actually respect RandomWeight. The old implementation picked a dictionary
        // entry uniformly, so every cosmetic was equally likely regardless of its configured weight.
        var totalWeight = 0f;
        foreach (var prototype in markings.Values)
        {
            totalWeight += Math.Max(0f, GetMarkingRandomWeight(prototype));
        }

        if (totalWeight <= 0f)
            return null;

        var roll = random.NextFloat(totalWeight);
        foreach (var (id, prototype) in markings)
        {
            roll -= Math.Max(0f, GetMarkingRandomWeight(prototype));
            if (roll <= 0f)
                return id;
        }

        return markings.Keys.Last();
        // VG-Tweak End
    }
    #endregion
}
