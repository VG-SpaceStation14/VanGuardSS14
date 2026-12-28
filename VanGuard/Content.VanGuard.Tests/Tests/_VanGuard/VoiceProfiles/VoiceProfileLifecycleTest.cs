#nullable enable
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.Sponsors;
using Content.Server._VanGuard.VoiceProfiles;
using Content.Server.Database;
using Content.Corvax.Interfaces.Shared;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Corvax.TTS;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

[TestFixture]
public sealed class VoiceProfileLifecycleTest : GameTest
{
    [Test]
    public async Task NewCharactersReceiveOnePermanentVoiceMatchingSex()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();

        var maleUser = new NetUserId(Guid.NewGuid());
        await CreateCharacterAsync(db, maleUser, 0, Sex.Male, "Male Character");
        var male = await manager.EnsurePersonalVoiceAsync(maleUser, 0);
        Assert.That(male, Is.Not.Null);
        Assert.That(male!.Value.Personal.Recipe.Sex, Is.EqualTo("Male"));
        Assert.That(male.Value.Personal.VoiceId, Does.StartWith("pv_"));

        var femaleUser = new NetUserId(Guid.NewGuid());
        await CreateCharacterAsync(db, femaleUser, 0, Sex.Female, "Female Character");
        var female = await manager.EnsurePersonalVoiceAsync(femaleUser, 0);
        Assert.That(female!.Value.Personal.Recipe.Sex, Is.EqualTo("Female"));

        var neutralUser = new NetUserId(Guid.NewGuid());
        await CreateCharacterAsync(db, neutralUser, 0, Sex.Unsexed, "Neutral Character");
        var neutral = await manager.EnsurePersonalVoiceAsync(neutralUser, 0);
        Assert.That(neutral!.Value.Personal.Recipe.Sex, Is.AnyOf("Male", "Female"));

        var repeated = await manager.EnsurePersonalVoiceAsync(maleUser, 0);
        Assert.That(repeated!.Value.Personal.VoiceId, Is.EqualTo(male.Value.Personal.VoiceId),
            "a character has exactly one permanent voice");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RegenerationReplacesOnlyTheCharactersVoice()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var system = pair.Server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<VoiceProfileSystem>();
        var userId = new NetUserId(Guid.NewGuid());

        await CreateCharacterAsync(db, userId, 0, Sex.Male, "First");
        await CreateCharacterAsync(db, userId, 1, Sex.Male, "Second");
        var first = (await manager.EnsurePersonalVoiceAsync(userId, 0))!.Value.Personal;
        var second = (await manager.EnsurePersonalVoiceAsync(userId, 1))!.Value.Personal;
        Assert.That(first.VoiceId, Is.Not.EqualTo(second.VoiceId));

        var error = await system.RandomizePersonalForUserAsync(userId, 0);
        Assert.That(error, Is.EqualTo(VoiceProfileError.None));
        var regenerated = (await manager.GetPersonalAsync(userId, 0))!;
        var untouched = (await manager.GetPersonalAsync(userId, 1))!;
        Assert.Multiple(() =>
        {
            Assert.That(regenerated.VoiceId, Is.Not.EqualTo(first.VoiceId));
            Assert.That(untouched.VoiceId, Is.EqualTo(second.VoiceId));
            Assert.That(regenerated.Name, Is.Not.Empty);
            Assert.That(untouched.Name, Is.EqualTo(second.Name));
        });

        var profile = await db.GetVoiceProfileForCharacterAsync(userId, 0);
        Assert.That(profile, Is.Not.Null);
        Assert.That(profile!.TTSProfile, Is.EqualTo(regenerated.VoiceId));

        Assert.That(await system.RandomizePersonalForUserAsync(userId, 0),
            Is.EqualTo(VoiceProfileError.Cooldown));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SaveApplyAndDeletePresetKeepAllObjectsIndependent()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var system = pair.Server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<VoiceProfileSystem>();
        var userId = new NetUserId(Guid.NewGuid());
        SetSponsorTier(pair.Server, userId, 1);

        await CreateCharacterAsync(db, userId, 0, Sex.Male, "Male Character");
        await CreateCharacterAsync(db, userId, 1, Sex.Female, "Female Character");
        var male = (await manager.EnsurePersonalVoiceAsync(userId, 0))!.Value.Personal;
        var female = (await manager.EnsurePersonalVoiceAsync(userId, 1))!.Value.Personal;

        var save = await system.SavePresetForUserAsync(userId, 0, -1, "Aidar");
        Assert.That(save.Error, Is.EqualTo(VoiceProfileError.None));
        Assert.That(save.VoiceId, Does.StartWith("vp_"));
        var preset = await db.GetActiveVoiceProfileAsync(save.VoiceId);
        Assert.That(preset, Is.Not.Null);
        Assert.That(preset!.Name, Is.EqualTo(VoiceProfileNameGenerator.PresetBaseName));
        Assert.That((await manager.GetPersonalAsync(userId, 0))!.VoiceId, Is.EqualTo(male.VoiceId),
            "saving a preset must not replace the personal voice");
        Assert.That((await manager.GetPersonalAsync(userId, 1))!.VoiceId, Is.EqualTo(female.VoiceId));

        var lookup = await manager.LookupVoiceAsync(save.VoiceId);
        Assert.That(lookup, Is.Not.Null, "TTS lookup must resolve an active account preset");
        Assert.That(lookup!.Value.Recipe.BaseSpeaker, Is.EqualTo(preset.BaseSpeaker));

        var appliedWrongSex = await system.ApplyPresetForUserAsync(userId, 1, save.Slot);
        Assert.That(appliedWrongSex, Is.EqualTo(VoiceProfileError.SexMismatch));
        Assert.That((await manager.GetPersonalAsync(userId, 1))!.VoiceId, Is.EqualTo(female.VoiceId));

        var changedRecipe = await manager.UpdatePersonalRecipeAsync(
            userId,
            0,
            new VoiceProfileRecipeData
            {
                BaseSpeaker = male.Recipe.BaseSpeaker,
                Sex = male.Recipe.Sex,
                PitchSemitones = male.Recipe.PitchSemitones + 0.5f,
                Tempo = male.Recipe.Tempo,
                WarmthDb = male.Recipe.WarmthDb,
                BrightnessDb = male.Recipe.BrightnessDb,
                ResonanceDb = male.Recipe.ResonanceDb,
            });
        Assert.That(changedRecipe, Is.Not.Null);
        Assert.That((await manager.GetPersonalAsync(userId, 0))!.VoiceId, Is.EqualTo(male.VoiceId));
        var presetAfterTuning = await db.GetActiveVoiceProfileAsync(save.VoiceId);
        Assert.That(presetAfterTuning!.PitchSemitones, Is.EqualTo(preset.PitchSemitones),
            "tuning the personal voice must not mutate the preset recipe");

        var applied = await system.ApplyPresetForUserAsync(userId, 0, save.Slot);
        Assert.That(applied, Is.EqualTo(VoiceProfileError.None));
        var copied = (await manager.GetPersonalAsync(userId, 0))!;
        var secondStill = (await manager.GetPersonalAsync(userId, 1))!;
        Assert.Multiple(() =>
        {
            Assert.That(copied.VoiceId, Is.Not.EqualTo(male.VoiceId));
            Assert.That(copied.VoiceId, Is.Not.EqualTo(save.VoiceId));
            Assert.That(copied.Recipe.PitchSemitones, Is.EqualTo(preset.PitchSemitones));
            Assert.That(copied.Name, Is.EqualTo(preset.Name));
            Assert.That(presetAfterTuning.PitchSemitones, Is.EqualTo(preset.PitchSemitones));
            Assert.That(secondStill.VoiceId, Is.EqualTo(female.VoiceId));
        });

        Assert.That(await system.DeletePresetForUserAsync(userId, save.Slot), Is.EqualTo(VoiceProfileError.None));
        Assert.That(await db.GetActiveVoiceProfileAsync(save.VoiceId), Is.Null);
        Assert.That(await manager.LookupVoiceAsync(save.VoiceId), Is.Null);
        Assert.That((await manager.GetPersonalAsync(userId, 0))!.VoiceId, Is.EqualTo(copied.VoiceId),
            "deleting a preset must not affect the copied personal voice");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RenamingPresetDoesNotChangeThePersonalVoice()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var system = pair.Server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<VoiceProfileSystem>();
        var userId = new NetUserId(Guid.NewGuid());
        SetSponsorTier(pair.Server, userId, 1);

        await CreateCharacterAsync(db, userId, 0, Sex.Male, "Renamed");
        var personal = (await manager.EnsurePersonalVoiceAsync(userId, 0))!.Value.Personal;
        var save = await system.SavePresetForUserAsync(userId, 0, -1, "Aidar");
        Assert.That(save.Error, Is.EqualTo(VoiceProfileError.None));

        Assert.That(await system.RenamePresetForUserAsync(userId, save.Slot, "Новое имя пресета"),
            Is.EqualTo(VoiceProfileError.None));

        var preset = await db.GetActiveVoiceProfileAsync(save.VoiceId);
        var after = (await manager.GetPersonalAsync(userId, 0))!;
        Assert.Multiple(() =>
        {
            Assert.That(preset!.Name, Is.EqualTo("Новое имя пресета"));
            Assert.That(preset.BaseSpeaker, Is.EqualTo("aidar"));
            Assert.That(after.Name, Is.EqualTo(personal.Name),
                "renaming a preset must not rename or replace the character voice");
            Assert.That(after.VoiceId, Is.EqualTo(personal.VoiceId));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LegacyVoiceTypesCoverAllVanGuardPrototypes()
    {
        var pair = await PoolManager.GetServerClient();
        var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();

        Assert.Multiple(() =>
        {
            Assert.That(VoiceProfileLegacyVoiceTypes.All, Has.Count.EqualTo(25));
            Assert.That(VoiceProfileLegacyVoiceTypes.ForSex("Male").Count(), Is.EqualTo(10));
            Assert.That(VoiceProfileLegacyVoiceTypes.ForSex("Female").Count(), Is.EqualTo(15));
        });

        var active = prototypes.EnumeratePrototypes<TTSVoicePrototype>()
            .Where(voice => voice.RoundStart)
            .ToList();
        Assert.That(active.Select(voice => voice.ID),
            Is.EquivalentTo(VoiceProfileLegacyVoiceTypes.All.Select(type => type.Id)));

        foreach (var type in VoiceProfileLegacyVoiceTypes.All)
        {
            Assert.That(prototypes.TryIndex<TTSVoicePrototype>(type.Id, out var voice), Is.True, type.Id);
            Assert.Multiple(() =>
            {
                Assert.That(voice!.Sex.ToString(), Is.EqualTo(type.Sex), type.Id);
                Assert.That(voice.Speaker, Does.StartWith(type.BaseSpeaker), type.Id);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SavedPresetUsesSelectedLegacyTypeAndUniqueNames()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var system = pair.Server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<VoiceProfileSystem>();
        var baseName = VoiceProfileNameGenerator.PresetBaseName;
        var userId = new NetUserId(Guid.NewGuid());
        SetSponsorTier(pair.Server, userId, 1);

        await CreateCharacterAsync(db, userId, 0, Sex.Male, "Legacy Type");
        var personal = (await manager.EnsurePersonalVoiceAsync(userId, 0))!.Value.Personal;

        var first = await system.SavePresetForUserAsync(userId, 0, -1, "AidarHigh");
        var second = await system.SavePresetForUserAsync(userId, 0, -1, "EugeneLow");
        Assert.That(first.Error, Is.EqualTo(VoiceProfileError.None));
        Assert.That(second.Error, Is.EqualTo(VoiceProfileError.None));
        Assert.That(first.VoiceId, Is.Not.EqualTo(second.VoiceId));

        var firstPreset = await db.GetActiveVoiceProfileAsync(first.VoiceId);
        var secondPreset = await db.GetActiveVoiceProfileAsync(second.VoiceId);
        var personalAfterSave = (await manager.GetPersonalAsync(userId, 0))!;
        Assert.Multiple(() =>
        {
            Assert.That(firstPreset!.Name, Is.EqualTo(baseName));
            Assert.That(secondPreset!.Name, Is.EqualTo($"{baseName} (1)"));
            Assert.That(firstPreset.BaseSpeaker, Is.EqualTo("aidar"));
            Assert.That(firstPreset.Sex, Is.EqualTo("Male"));
            Assert.That(firstPreset.PitchSemitones, Is.EqualTo(1.009).Within(0.001));
            Assert.That(secondPreset.BaseSpeaker, Is.EqualTo("eugene"));
            Assert.That(secondPreset.PitchSemitones, Is.EqualTo(-0.527).Within(0.001));
            Assert.That(firstPreset.Tempo, Is.EqualTo(personal.Recipe.Tempo),
                "the selected legacy type must not discard the current processing settings");
            Assert.That(personalAfterSave.VoiceId, Is.EqualTo(personal.VoiceId),
                "saving a typed preset must not replace the personal voice");
        });

        var lookup = await manager.LookupVoiceAsync(first.VoiceId);
        Assert.That(lookup, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(lookup!.Value.Recipe.BaseSpeaker, Is.EqualTo("aidar"));
            Assert.That(lookup.Value.Recipe.PitchSemitones, Is.EqualTo(1.009).Within(0.001));
        });

        Assert.That(await system.ApplyPresetForUserAsync(userId, 0, first.Slot),
            Is.EqualTo(VoiceProfileError.None));
        var applied = (await manager.GetPersonalAsync(userId, 0))!;
        var firstAfterApply = await db.GetActiveVoiceProfileAsync(first.VoiceId);
        var secondAfterApply = await db.GetActiveVoiceProfileAsync(second.VoiceId);
        Assert.Multiple(() =>
        {
            Assert.That(applied.Recipe.BaseSpeaker, Is.EqualTo("aidar"));
            Assert.That(applied.Recipe.PitchSemitones, Is.EqualTo(1.009).Within(0.001));
            Assert.That(applied.Name, Is.EqualTo(baseName));
            Assert.That(firstAfterApply!.BaseSpeaker, Is.EqualTo("aidar"));
            Assert.That(secondAfterApply!.BaseSpeaker, Is.EqualTo("eugene"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PresetSaveRejectsWrongSexOrUnknownLegacyType()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var system = pair.Server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<VoiceProfileSystem>();
        var userId = new NetUserId(Guid.NewGuid());
        SetSponsorTier(pair.Server, userId, 1);

        await CreateCharacterAsync(db, userId, 0, Sex.Male, "Type Validation");
        var personal = (await manager.EnsurePersonalVoiceAsync(userId, 0))!.Value.Personal;

        Assert.That((await system.SavePresetForUserAsync(userId, 0, -1, "Baya")).Error,
            Is.EqualTo(VoiceProfileError.SexMismatch));
        Assert.That((await system.SavePresetForUserAsync(userId, 0, -1, "NotAVoiceType")).Error,
            Is.EqualTo(VoiceProfileError.InvalidVoiceType));
        Assert.That((await manager.GetPersonalAsync(userId, 0))!.VoiceId, Is.EqualTo(personal.VoiceId));

        await pair.CleanReturnAsync();
    }

    [Test]
    public void PresetNamesUseTheFirstFreeSuffix()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceProfileSystem.NextPresetName("Голос", Array.Empty<string>()), Is.EqualTo("Голос"));
            Assert.That(VoiceProfileSystem.NextPresetName("Голос", new[] { "Голос" }), Is.EqualTo("Голос (1)"));
            Assert.That(VoiceProfileSystem.NextPresetName("Голос", new[] { "Голос", "Голос (1)", "Голос (2)" }),
                Is.EqualTo("Голос (3)"));
            Assert.That(VoiceProfileSystem.NextPresetName("Голос", new[] { "голос", "Голос (2)" }),
                Is.EqualTo("Голос (1)"));
        });
    }

    [Test]
    public async Task OrdinaryPlayersCannotSaveAndSponsorsCannotExceedSlots()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var system = pair.Server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<VoiceProfileSystem>();
        var userId = new NetUserId(Guid.NewGuid());

        await CreateCharacterAsync(db, userId, 0, Sex.Male, "Sponsor Character");
        await manager.EnsurePersonalVoiceAsync(userId, 0);

        var ordinary = await system.SavePresetForUserAsync(userId, 0, -1, "Aidar");
        Assert.That(ordinary.Error, Is.EqualTo(VoiceProfileError.NotSponsored));

        SetSponsorTier(pair.Server, userId, 1);
        var first = await system.SavePresetForUserAsync(userId, 0, -1, "Aidar");
        var second = await system.SavePresetForUserAsync(userId, 0, -1, "Aidar");
        Assert.That(first.Error, Is.EqualTo(VoiceProfileError.None));
        Assert.That(second.Error, Is.EqualTo(VoiceProfileError.None));
        Assert.That(first.VoiceId, Is.Not.EqualTo(second.VoiceId));

        var over = await system.SavePresetForUserAsync(userId, 0, -1, "Aidar");
        Assert.That(over.Error, Is.EqualTo(VoiceProfileError.QuotaExceeded));

        Assert.That(await system.DeletePresetForUserAsync(userId, first.Slot), Is.EqualTo(VoiceProfileError.None));
        var reuse = await system.SavePresetForUserAsync(userId, 0, -1, "Aidar");
        Assert.That(reuse.Error, Is.EqualTo(VoiceProfileError.None),
            "deleting a preset must free a slot for a new save");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RequestedVoiceSexRespectsTheCharacterSexRules()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var system = pair.Server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<VoiceProfileSystem>();
        var cfg = pair.Server.ResolveDependency<IConfigurationManager>();
        var userId = new NetUserId(Guid.NewGuid());

        await Server.WaitPost(() => cfg.SetCVar(CCCVars.TTSVoiceRandomCooldown, 0f));
        try
        {
            await CreateCharacterAsync(db, userId, 0, Sex.Male, "Male");
            await CreateCharacterAsync(db, userId, 1, Sex.Female, "Female");
            await CreateCharacterAsync(db, userId, 2, Sex.Unsexed, "Neutral");
            await manager.EnsurePersonalVoiceAsync(userId, 0);
            await manager.EnsurePersonalVoiceAsync(userId, 1);
            await manager.EnsurePersonalVoiceAsync(userId, 2);

            Assert.That(await system.RandomizePersonalForUserAsync(userId, 0, "Female"),
                Is.EqualTo(VoiceProfileError.SexMismatch));
            Assert.That(await system.RandomizePersonalForUserAsync(userId, 0, "Male"),
                Is.EqualTo(VoiceProfileError.None));
            Assert.That((await manager.GetPersonalAsync(userId, 0))!.Recipe.Sex, Is.EqualTo("Male"));

            Assert.That(await system.RandomizePersonalForUserAsync(userId, 1, "Male"),
                Is.EqualTo(VoiceProfileError.SexMismatch));
            Assert.That(await system.RandomizePersonalForUserAsync(userId, 1, "Female"),
                Is.EqualTo(VoiceProfileError.None));
            Assert.That((await manager.GetPersonalAsync(userId, 1))!.Recipe.Sex, Is.EqualTo("Female"));

            Assert.That(await system.RandomizePersonalForUserAsync(userId, 2, "Male"),
                Is.EqualTo(VoiceProfileError.None));
            Assert.That((await manager.GetPersonalAsync(userId, 2))!.Recipe.Sex, Is.EqualTo("Male"));
            Assert.That(await system.RandomizePersonalForUserAsync(userId, 2, "Female"),
                Is.EqualTo(VoiceProfileError.None));
            Assert.That((await manager.GetPersonalAsync(userId, 2))!.Recipe.Sex, Is.EqualTo("Female"));
        }
        finally
        {
            await Server.WaitPost(() => cfg.SetCVar(CCCVars.TTSVoiceRandomCooldown, 3f));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConcurrentGenerationForDifferentCharactersStaysIndependent()
    {
        var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var manager = pair.Server.ResolveDependency<VoiceProfileManager>();
        var userId = new NetUserId(Guid.NewGuid());
        await CreateCharacterAsync(db, userId, 0, Sex.Male, "First");
        await CreateCharacterAsync(db, userId, 1, Sex.Female, "Second");

        var tasks = new[]
        {
            manager.EnsurePersonalVoiceAsync(userId, 0, true),
            manager.EnsurePersonalVoiceAsync(userId, 1, true),
        };
        await Task.WhenAll(tasks);

        var first = (await manager.GetPersonalAsync(userId, 0))!;
        var second = (await manager.GetPersonalAsync(userId, 1))!;
        Assert.Multiple(() =>
        {
            Assert.That(first.VoiceId, Is.Not.EqualTo(second.VoiceId));
            Assert.That(first.Recipe.Sex, Is.EqualTo("Male"));
            Assert.That(second.Recipe.Sex, Is.EqualTo("Female"));
            Assert.That(first.Name, Is.Not.Empty);
            Assert.That(second.Name, Is.Not.Empty);
        });

        await pair.CleanReturnAsync();
    }

    private static async Task CreateCharacterAsync(
        IServerDbManager db,
        NetUserId userId,
        int slot,
        Sex sex,
        string name)
    {
        var profile = new HumanoidCharacterProfile
        {
            Name = name,
            Species = sex == Sex.Unsexed ? "Arachnid" : "Human",
            TTSVoice = sex == Sex.Female ? "Baya" : "Aidar",
        }.WithSex(sex).WithVoice(new ProtoId<EmoteSoundsPrototype>(sex switch
        {
            Sex.Male => "MaleHuman",
            Sex.Female => "FemaleHuman",
            _ => "UnisexArachnid",
        }));

        if (slot == 0)
            await db.InitPrefsAsync(userId, profile, default);
        else
            await db.SaveCharacterSlotAsync(userId, profile, slot);
    }

    private static void SetSponsorTier(
        RobustIntegrationTest.ServerIntegrationInstance server,
        NetUserId userId,
        int tier)
    {
        var sponsors = server.ResolveDependency<ISharedSponsorsManager>();
        Assert.That(sponsors, Is.InstanceOf<DiscordSponsorManager>());
        var field = typeof(DiscordSponsorManager).GetField("_cache", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(field, Is.Not.Null);
        var cache = (ConcurrentDictionary<NetUserId, (int Tier, DateTime Until)>) field!.GetValue(sponsors)!;
        if (tier <= 0)
            cache.TryRemove(userId, out _);
        else
            cache[userId] = (tier, DateTime.UtcNow.AddHours(1));
    }
}
