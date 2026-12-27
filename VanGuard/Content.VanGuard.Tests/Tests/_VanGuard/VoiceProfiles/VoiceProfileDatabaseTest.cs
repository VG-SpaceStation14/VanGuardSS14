#nullable enable
using System;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.VoiceProfiles;
using Content.Server.Database;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Serialization.Manager;
using Robust.UnitTesting;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

[TestFixture]
public sealed class VoiceProfileDatabaseTest : GameTest
{
    private static ServerDbSqlite GetDb(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var serialization = server.ResolveDependency<ISerializationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        return new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog, serialization, false);
    }

    [Test]
    public async Task PersonalVoiceRecipeIsServerOwnedAndNotOverwrittenByClientSave()
    {
        var pair = await PoolManager.GetServerClient();
        var db = GetDb(pair.Server);
        var userId = new NetUserId(Guid.NewGuid());
        var profile = new HumanoidCharacterProfile
        {
            Name = "Voice Test",
            Species = "Human",
            TTSVoice = "Aidar",
            TTSProfile = "vp_client_spoof",
        };

        await db.InitPrefsAsync(userId, profile);
        await db.SaveCharacterSlotAsync(userId, profile, 0);

        var prefs = await db.GetPlayerPreferencesAsync(userId);
        Assert.That(prefs, Is.Not.Null);
        Assert.That(prefs!.Profiles[0].TTSProfile, Is.Null,
            "the client-supplied profile id must never become the character voice");

        Assert.That(await db.SetCharacterVoiceIdForTestsAsync(userId, 0, "pv_server_owned"), Is.True);
        await db.SaveCharacterSlotAsync(userId, profile.WithTtsProfile("vp_another_spoof"), 0);
        prefs = await db.GetPlayerPreferencesAsync(userId);
        Assert.That(prefs!.Profiles[0].TTSProfile, Is.EqualTo("pv_server_owned"),
            "saving a character must not overwrite the server-owned personal voice id");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VoiceSlotAndCooldownJsonRoundTrips()
    {
        var pair = await PoolManager.GetServerClient();
        var db = GetDb(pair.Server);
        var userId = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(userId, new HumanoidCharacterProfile());

        const string data = "{\"Slots\":[{\"Slot\":0,\"VoiceId\":\"vp_abc\"}],\"LastRandomizedAt\":\"2026-01-01T00:00:00.0000000+00:00\"}";
        await db.SaveTtsVoiceDataAsync(userId, data);

        Assert.That(await db.GetTtsVoiceDataAsync(userId), Is.EqualTo(data));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LegacyVoiceMigrationIsPerCharacterIdempotentAndArchivesDrafts()
    {
        var pair = await PoolManager.GetServerClient();
        var db = GetDb(pair.Server);
        var userId = new NetUserId(Guid.NewGuid());
        var now = DateTime.UtcNow;

        var male = new HumanoidCharacterProfile
        {
            Name = "Legacy Male",
            Species = "Human",
            TTSVoice = "Aidar",
        }.WithSex(Sex.Male);
        await db.InitPrefsAsync(userId, male);

        var female = new HumanoidCharacterProfile
        {
            Name = "Legacy Female",
            Species = "Human",
            TTSVoice = "Baya",
        }.WithSex(Sex.Female);
        await db.SaveCharacterSlotAsync(userId, female, 1);

        var presetRecipe = new Content.Shared._VanGuard.VoiceProfiles.VoiceProfileRecipeData
        {
            BaseSpeaker = "baya",
            Sex = "Female",
            PitchSemitones = 1,
            Tempo = 1.03f,
        };
        var preset = new DbVoiceProfile
        {
            VoiceId = "vp_legacy_preset",
            Owner = userId.UserId,
            Name = "Старый пресет",
            IsDraft = false,
            CreatedAt = now,
        };
        VoiceProfileMapping.SetPreset(preset, "Старый пресет", presetRecipe);
        await db.AddVoiceProfileAsync(preset);

        var selectedDraftRecipe = new Content.Shared._VanGuard.VoiceProfiles.VoiceProfileRecipeData
        {
            BaseSpeaker = "aidar",
            Sex = "Male",
            PitchSemitones = -1,
            Tempo = 1.01f,
        };
        var selectedDraft = new DbVoiceProfile
        {
            VoiceId = "vd_selected",
            Owner = userId.UserId,
            Name = "Старый выбранный голос",
            IsDraft = true,
            CreatedAt = now,
            ExpiresAt = now.AddHours(1),
        };
        VoiceProfileMapping.SetPreset(selectedDraft, selectedDraft.Name, selectedDraftRecipe);
        await db.AddVoiceProfileAsync(selectedDraft);

        var orphanDraft = new DbVoiceProfile
        {
            VoiceId = "vd_orphan",
            Owner = userId.UserId,
            Name = "Старый лишний черновик",
            IsDraft = true,
            CreatedAt = now,
            ExpiresAt = now.AddHours(1),
        };
        VoiceProfileMapping.SetPreset(orphanDraft, orphanDraft.Name, selectedDraftRecipe);
        await db.AddVoiceProfileAsync(orphanDraft);

        await db.SetCharacterVoiceIdForTestsAsync(userId, 0, selectedDraft.VoiceId);
        await db.SaveTtsVoiceDataAsync(
            userId,
            "{\"Slots\":[{\"Slot\":0,\"VoiceId\":\"vp_legacy_preset\"}],\"LastRandomizedAt\":\"2026-01-01T00:00:00.0000000+00:00\",\"DraftVoiceIds\":[\"vd_selected\",\"vd_orphan\"],\"DraftVoiceId\":\"vd_selected\"}");

        await db.MigrateLegacyVoiceProfilesAsync();

        var migrated = await db.GetVoiceProfileForCharacterAsync(userId, 0);
        Assert.That(migrated, Is.Not.Null);
        Assert.That(migrated!.TTSProfile, Does.StartWith("pv_"));
        Assert.That(migrated.VoiceName, Is.EqualTo(selectedDraft.Name));
        Assert.That(migrated.VoiceSex, Is.EqualTo("Male"));
        Assert.That(migrated.VoiceBaseSpeaker, Is.EqualTo("aidar"));
        Assert.That(migrated.VoicePitchSemitones, Is.EqualTo(-1).Within(0.001));
        Assert.That(migrated.VoiceTempo, Is.EqualTo(1.01).Within(0.001));

        var generated = await db.GetVoiceProfileForCharacterAsync(userId, 1);
        Assert.That(generated, Is.Not.Null);
        Assert.That(generated!.TTSProfile, Does.StartWith("pv_"));
        Assert.That(generated.VoiceSex, Is.EqualTo("Female"), "a character without a voice gets one for her sex");
        Assert.That(generated.VoiceName, Is.Not.Empty);
        Assert.That(generated.TTSProfile, Is.Not.EqualTo(migrated.TTSProfile));

        Assert.That(await db.GetActiveVoiceProfileAsync(preset.VoiceId), Is.Not.Null,
            "a saved sponsor preset must survive the migration");
        Assert.That((await db.GetVoiceProfileAsync(selectedDraft.VoiceId))!.IsArchived, Is.True);
        Assert.That((await db.GetVoiceProfileAsync(orphanDraft.VoiceId))!.IsArchived, Is.True);
        Assert.That((await db.GetVoiceProfileAsync(selectedDraft.VoiceId))!.ExpiresAt, Is.Null,
            "archived rows must not be retained under a TTL");

        var account = await db.GetTtsVoiceDataAsync(userId);
        Assert.That(account, Is.Not.Null);
        Assert.That(account, Does.Not.Contain("vd_selected"));
        Assert.That(account, Does.Not.Contain("vd_orphan"));
        Assert.That(account, Does.Contain("vp_legacy_preset"));

        var voiceId = migrated.TTSProfile;
        var generatedId = generated.TTSProfile;
        await db.MigrateLegacyVoiceProfilesAsync();

        var second = await db.GetVoiceProfileForCharacterAsync(userId, 0);
        var secondGenerated = await db.GetVoiceProfileForCharacterAsync(userId, 1);
        Assert.Multiple(() =>
        {
            Assert.That(second!.TTSProfile, Is.EqualTo(voiceId), "migration must not create a second personal voice");
            Assert.That(secondGenerated!.TTSProfile, Is.EqualTo(generatedId));
            Assert.That(second.VoiceName, Is.EqualTo(migrated.VoiceName));
            Assert.That(secondGenerated.VoiceName, Is.EqualTo(generated.VoiceName));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PresetOwnershipRenameAndDeleteAreOwnerScoped()
    {
        var pair = await PoolManager.GetServerClient();
        var db = GetDb(pair.Server);
        var owner = new NetUserId(Guid.NewGuid());
        var other = new NetUserId(Guid.NewGuid());
        var now = DateTime.UtcNow;
        var recipe = new Content.Shared._VanGuard.VoiceProfiles.VoiceProfileRecipeData
        {
            BaseSpeaker = "aidar",
            Sex = "Male",
        };
        var preset = new DbVoiceProfile
        {
            VoiceId = "vp_owner_test",
            Owner = owner.UserId,
            Name = "Owned",
            IsDraft = false,
            CreatedAt = now,
        };
        VoiceProfileMapping.SetPreset(preset, preset.Name, recipe);
        await db.AddVoiceProfileAsync(preset);

        Assert.That(await db.RenameVoiceProfileAsync(other, preset.VoiceId, "Stolen"), Is.False);
        Assert.That(await db.DeleteVoiceProfileAsync(other, preset.VoiceId), Is.False);
        Assert.That(await db.RenameVoiceProfileAsync(owner, preset.VoiceId, "Renamed"), Is.True);
        Assert.That((await db.GetActiveVoiceProfileAsync(preset.VoiceId))!.Name, Is.EqualTo("Renamed"));

        Assert.That(await db.DeleteVoiceProfileAsync(owner, preset.VoiceId), Is.True);
        Assert.That(await db.GetActiveVoiceProfileAsync(preset.VoiceId), Is.Null);

        await pair.CleanReturnAsync();
    }
}
