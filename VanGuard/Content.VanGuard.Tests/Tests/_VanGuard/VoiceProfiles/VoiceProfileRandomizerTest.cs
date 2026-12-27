#nullable enable
using System;
using System.Collections.Generic;
using Content.Server._VanGuard.VoiceProfiles;
using Content.Shared._VanGuard.VoiceProfiles;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

[TestFixture]
public sealed class VoiceProfileRandomizerTest
{
    [Test]
    public void RandomRecipesStayValidAndDiverse()
    {
        var rng = new Random(42);
        var seen = new HashSet<string>();
        for (var i = 0; i < 200; i++)
        {
            var recipe = VoiceProfileRandomizer.RandomRecipe(i % 2 == 0 ? "Male" : "Female", rng);
            Assert.That(VoiceProfileRecipeRules.IsValid(recipe), Is.True);
            seen.Add($"{recipe.BaseSpeaker}|{recipe.PitchSemitones}|{recipe.Tempo}|{recipe.WarmthDb}|{recipe.BrightnessDb}|{recipe.ResonanceDb}");
        }

        Assert.That(seen.Count, Is.GreaterThan(20), "the randomizer must not collapse into near-identical voices");
    }

    [Test]
    public void RecipeValidatorRejectsBrokenClientRecipes()
    {
        var good = new VoiceProfileRecipeData
        {
            BaseSpeaker = "kseniya",
            Sex = "Female",
            PitchSemitones = 1,
            Tempo = 1.03f,
            WarmthDb = 1.5f,
            BrightnessDb = -1.5f,
            ResonanceDb = 2,
        };
        Assert.That(VoiceProfileRecipeRules.IsValid(good), Is.True);

        var bad = new VoiceProfileRecipeData
        {
            BaseSpeaker = "kseniya",
            Sex = "Male",
        };
        Assert.That(VoiceProfileRecipeRules.IsValid(bad), Is.False, "base voice and sex must match");

        good.PitchSemitones = 10;
        Assert.That(VoiceProfileRecipeRules.IsValid(good), Is.False, "pitch must stay in range");

        good.PitchSemitones = float.NaN;
        Assert.That(VoiceProfileRecipeRules.IsValid(good), Is.False, "NaN must be rejected");
    }

    [Test]
    public void VoiceIdsAreOpaqueAndPrefixed()
    {
        var profile = VoiceProfileIdGenerator.NewProfileId();
        var personal = VoiceProfileIdGenerator.NewPersonalId();

        Assert.Multiple(() =>
        {
            Assert.That(profile, Does.StartWith("vp_"));
            Assert.That(personal, Does.StartWith("pv_"));
            Assert.That(profile.Length, Is.EqualTo(35));
            Assert.That(personal.Length, Is.EqualTo(35));
            Assert.That(profile, Is.Not.EqualTo(VoiceProfileIdGenerator.NewProfileId()));
        });
    }
    [Test]
    public void GeneratedNamesAreNaturalUniqueAndNeverExposeBaseSpeakers()
    {
        var rng = new Random(7);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < 50; i++)
        {
            var name = VoiceProfileNameGenerator.Generate(rng, used);
            Assert.That(name, Is.Not.Empty);
            Assert.That(used.Add(name), Is.True, "generated profile names must be unique among active cards");
            Assert.That(name, Does.Not.Contain("aidar").IgnoreCase);
            Assert.That(name, Does.Not.Contain("eugene").IgnoreCase);
            Assert.That(name, Does.Not.Contain("baya").IgnoreCase);
            Assert.That(name, Does.Not.Contain("kseniya").IgnoreCase);
            Assert.That(name, Does.Not.Contain("xenia").IgnoreCase);
            Assert.That(name, Does.Not.Contain("slot").IgnoreCase);
        }
    }

}
