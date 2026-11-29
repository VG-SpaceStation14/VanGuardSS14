#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Markings.ColoringTypes;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Humanoid;

/// <summary>
///     Checks the properties of the random character palette: related parts should stay in one color family,
///     markings should not independently pick unrelated colors, and every species should remain valid and varied.
/// </summary>
[TestFixture]
public sealed class HumanoidRandomizationTest : GameTest
{
    [SidedDependency(Side.Server)] private MarkingManager _markings = default!;

    private const int SamplesPerSpecies = 12;

    private static readonly ProtoId<SpeciesPrototype> Human = "Human";

    [Test]
    [Description("Random appearances keep automatic markings in the same color family as the body.")]
    public async Task RandomAppearancesUseCoherentPalettes()
    {
        await Server.WaitAssertion(() =>
        {
            var speciesIds = SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Select(p => p.ID).ToArray();
            Assert.That(speciesIds, Is.Not.Empty);

            foreach (var speciesId in speciesIds)
            {
                for (var i = 0; i < SamplesPerSpecies; i++)
                {
                    var profile = HumanoidCharacterProfile.RandomWithSpecies(speciesId);
                    AssertCoherentPalette(profile, $"{speciesId} sample {i}");
                }
            }
        });
    }

    [Test]
    [Description("Every species still generates valid markings and respects layer, group, sex and sponsor restrictions.")]
    public async Task RandomAppearancesRemainValid()
    {
        await Server.WaitAssertion(() =>
        {
            var speciesIds = SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Select(p => p.ID).ToArray();

            foreach (var speciesId in speciesIds)
            {
                var markingData = _markings.GetMarkingData(speciesId);

                for (var i = 0; i < SamplesPerSpecies; i++)
                {
                    var profile = HumanoidCharacterProfile.RandomWithSpecies(speciesId);
                    var appearance = profile.Appearance;
                    var skinType = SProtoMan.Index(SProtoMan.Index<SpeciesPrototype>(speciesId).SkinColoration);
                    Assert.That(skinType.Strategy.VerifyClampedSkinColor(appearance.SkinColor, out var reason),
                        Is.True, $"{speciesId}: skin color {appearance.SkinColor} failed verification: {reason}");

                    foreach (var (organ, layers) in appearance.Markings)
                    {
                        Assert.That(markingData.TryGetValue(organ, out var organData), Is.True,
                            $"{speciesId}: appearance contains markings for unknown organ {organ}");
                        var group = SProtoMan.Index(organData.Group);
                        var counts = new Dictionary<HumanoidVisualLayers, int>();

                        foreach (var (layer, markings) in layers)
                        {
                            foreach (var marking in markings)
                            {
                                var prototype = SProtoMan.Index<MarkingPrototype>(marking.MarkingId);
                                using (Assert.EnterMultipleScope())
                                {
                                    Assert.That(_markings.CanBeApplied(organData.Group, profile.Sex, prototype), Is.True,
                                        $"{speciesId}: marking {prototype.ID} cannot be applied to {organData.Group} for {profile.Sex}");
                                    Assert.That(prototype.SponsorOnly, Is.False,
                                        $"{speciesId}: random appearance contains sponsor-only marking {prototype.ID}");
                                    Assert.That(organData.Layers, Does.Contain(prototype.BodyPart),
                                        $"{speciesId}: organ {organ} has no layer for {prototype.ID}");
                                    Assert.That(marking.MarkingColors, Has.Count.EqualTo(prototype.Sprites.Count),
                                        $"{speciesId}: {prototype.ID} has a wrong number of colors");
                                }

                                counts[layer] = counts.GetValueOrDefault(layer) + 1;
                            }
                        }

                        foreach (var (layer, count) in counts)
                        {
                            if (!group.Limits.TryGetValue(layer, out var limits))
                                continue;

                            Assert.That(count, Is.LessThanOrEqualTo(limits.Limit),
                                $"{speciesId}: layer {layer} has {count} markings but limit is {limits.Limit}");
                        }
                    }
                }
            }
        });
    }

    [Test]
    [Description("Required markings are generated when the species has usable non-sponsor options.")]
    public async Task RequiredMarkingsAreGenerated()
    {
        await Server.WaitAssertion(() =>
        {
            var speciesIds = SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Select(p => p.ID).ToArray();

            foreach (var speciesId in speciesIds)
            {
                var species = SProtoMan.Index<SpeciesPrototype>(speciesId);
                var profile = HumanoidCharacterProfile.RandomWithSpecies(speciesId);
                var markingData = _markings.GetMarkingData(speciesId);

                foreach (var (organ, organData) in markingData)
                {
                    var group = SProtoMan.Index(organData.Group);
                    foreach (var (layerKey, limits) in group.Limits)
                    {
                        if (layerKey is not HumanoidVisualLayers layer ||
                            !limits.Required ||
                            !organData.Layers.Contains(layer))
                        {
                            continue;
                        }

                        var available = _markings.MarkingsByLayerAndGroupAndSex(layer, organData.Group, profile.Sex)
                            .Values.Any(marking => !marking.SponsorOnly);
                        if (!available && limits.Default.Count == 0)
                            continue;

                        var hasMarking = profile.Appearance.Markings.TryGetValue(organ, out var layers) &&
                                         layers.TryGetValue(layer, out var selected) &&
                                         selected.Count > 0;

                        Assert.That(hasMarking, Is.True,
                            $"{speciesId}: required layer {layer} on {organ} got no marking");
                    }
                }
            }
        });
    }

    [Test]
    [Description("Repeated randomization produces different appearances.")]
    public async Task RandomizationVaries()
    {
        await Server.WaitAssertion(() =>
        {
            var speciesIds = SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Select(p => p.ID).ToArray();

            foreach (var speciesId in speciesIds)
            {
                var signatures = new HashSet<string>();
                for (var i = 0; i < SamplesPerSpecies; i++)
                {
                    var profile = HumanoidCharacterProfile.RandomWithSpecies(speciesId);
                    signatures.Add(Signature(profile));
                }

                Assert.That(signatures.Count, Is.GreaterThan(1),
                    $"{speciesId}: all {SamplesPerSpecies} random appearances were identical");
            }
        });
    }

    [Test]
    [Description("Locked appearance values survive randomization and still drive the generated marking palette.")]
    public async Task LockedAppearanceValuesArePreserved()
    {
        await Server.WaitAssertion(() =>
        {
            var species = SProtoMan.Index(Human);
            var lockedSkin = Color.FromHex("#5A3A22");
            var lockedEye = Color.Blue;

            var baseAppearance = HumanoidCharacterAppearance.DefaultWithSpecies(Human, Sex.Male)
                .WithSkinColor(lockedSkin)
                .WithEyeColor(lockedEye);

            var untouched = HumanoidCharacterAppearance.Random(species, Sex.Male,
                HumanoidCharacterProfile.RandomizeCfg.None, baseAppearance);
            Assert.Multiple(() =>
            {
                Assert.That(untouched.SkinColor, Is.EqualTo(baseAppearance.SkinColor));
                Assert.That(untouched.EyeColor, Is.EqualTo(baseAppearance.EyeColor));
            });

            for (var i = 0; i < SamplesPerSpecies; i++)
            {
                var randomizedMarkings = HumanoidCharacterAppearance.Random(species, Sex.Male,
                    HumanoidCharacterProfile.RandomizeCfg.Markings, baseAppearance);
                Assert.That(randomizedMarkings.SkinColor, Is.EqualTo(lockedSkin),
                    "Locked skin color was changed while randomizing markings");
                Assert.That(randomizedMarkings.EyeColor, Is.EqualTo(lockedEye),
                    "Locked eye color was changed while randomizing markings");
                AssertAutomaticMarkingsFollowSkin(randomizedMarkings, $"{species.ID} locked skin sample {i}");
            }
        });
    }

    private void AssertCoherentPalette(HumanoidCharacterProfile profile, string context)
    {
        var species = SProtoMan.Index<SpeciesPrototype>(profile.Species);
        var skinType = SProtoMan.Index(species.SkinColoration);
        var skin = profile.Appearance.SkinColor;
        var skinHsv = Color.ToHsv(skin);
        var automaticColors = new List<Color>();
        var markingData = _markings.GetMarkingData(species);

        foreach (var (organ, layers) in profile.Appearance.Markings)
        {
            if (!markingData.TryGetValue(organ, out var organData))
                continue;

            var group = SProtoMan.Index(organData.Group);
            foreach (var (layer, markings) in layers)
            {
                var isHair = layer is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair;

                foreach (var marking in markings)
                {
                    if (!SProtoMan.TryIndex<MarkingPrototype>(marking.MarkingId, out var prototype))
                        continue;

                    // Realistic hair intentionally uses its own natural palette instead of the body hue.
                    if (isHair && skinType.RealisticColors)
                        continue;

                    if (prototype.ForcedColoring ||
                        group.Appearances.GetValueOrDefault(prototype.BodyPart)?.MatchSkin == true)
                    {
                        continue;
                    }

                    for (var i = 0; i < prototype.Sprites.Count && i < marking.MarkingColors.Count; i++)
                    {
                        var coloring = prototype.Sprites[i].Coloring ?? prototype.Coloring.Default;
                        if (!IsAutomaticColoring(coloring))
                            continue;

                        var color = marking.MarkingColors[i];
                        // Hair is a related shade, but it is not one of the body/accent color slots.
                        if (!isHair)
                            automaticColors.Add(color);

                        var colorHsv = Color.ToHsv(color);
                        if (skinHsv.Y <= 0.05f || colorHsv.Y <= 0.05f)
                            continue;

                        Assert.That(HueDistance(skinHsv.X, colorHsv.X), Is.LessThanOrEqualTo(0.08f),
                            $"{context}: automatic marking color {color.ToHex()} is not in the body hue family {skin.ToHex()}");
                    }
                }
            }
        }

        // The body plus one accent means at most two hue families for automatic colors.
        var hueFamilies = automaticColors
            .Where(color => Color.ToHsv(color).Y > 0.05f)
            .Select(color => (int) MathF.Round(Color.ToHsv(color).X * 40f))
            .Distinct()
            .Count();
        Assert.That(hueFamilies, Is.LessThanOrEqualTo(2),
            $"{context}: automatic body and marking colors use more than two hue families");
    }

    private void AssertAutomaticMarkingsFollowSkin(HumanoidCharacterAppearance appearance, string context)
    {
        var skinHsv = Color.ToHsv(appearance.SkinColor);
        if (skinHsv.Y <= 0.05f)
            return;

        foreach (var layers in appearance.Markings.Values)
        {
            foreach (var markings in layers.Values)
            {
                foreach (var marking in markings)
                {
                    if (!SProtoMan.TryIndex<MarkingPrototype>(marking.MarkingId, out var prototype) ||
                        prototype.ForcedColoring)
                    {
                        continue;
                    }

                    // Realistic hair is intentionally not tied to the body hue, and non-realistic
                    // hair is covered by the palette test. Skip both here.
                    if (prototype.BodyPart is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair)
                        continue;

                    for (var i = 0; i < prototype.Sprites.Count && i < marking.MarkingColors.Count; i++)
                    {
                        var coloring = prototype.Sprites[i].Coloring ?? prototype.Coloring.Default;
                        if (!IsAutomaticColoring(coloring))
                            continue;

                        var colorHsv = Color.ToHsv(marking.MarkingColors[i]);
                        if (colorHsv.Y <= 0.05f)
                            continue;

                        Assert.That(HueDistance(skinHsv.X, colorHsv.X), Is.LessThanOrEqualTo(0.08f),
                            $"{context}: {prototype.ID} uses {marking.MarkingColors[i].ToHex()} outside of the locked skin hue");
                    }
                }
            }
        }
    }

    private static bool IsAutomaticColoring(LayerColoringDefinition coloring)
    {
        // A shaded skin layer is still derived from the body color, even though it is explicit data.
        if (coloring.Type is SkinShadeColoring)
            return true;

        if (coloring.Type != null)
            return false;

        return coloring.FallbackTypes.Count == 0 ||
               coloring.FallbackTypes.Count == 1 && coloring.FallbackTypes[0] is SkinColoring;
    }

    private static float HueDistance(float first, float second)
    {
        var distance = MathF.Abs(first - second);
        return MathF.Min(distance, 1f - distance);
    }

    private static string Signature(HumanoidCharacterProfile profile)
    {
        var appearance = profile.Appearance;
        var markings = appearance.Markings
            .OrderBy(entry => entry.Key.Id)
            .Select(entry => string.Join("|", entry.Value
                .OrderBy(layer => layer.Key)
                .Select(layer => $"{layer.Key}:{string.Join(",", layer.Value.Select(marking => marking.MarkingId.Id))}")))
            .ToArray();

        return $"{appearance.SkinColor.ToHex()}:{appearance.EyeColor.ToHex()}:{string.Join(";", markings)}";
    }
}
