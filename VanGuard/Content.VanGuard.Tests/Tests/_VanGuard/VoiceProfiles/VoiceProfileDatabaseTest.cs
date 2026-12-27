#nullable enable
using System;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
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
    public async Task VoiceProfileCharacterIdRoundTrips()
    {
        var pair = await PoolManager.GetServerClient();
        var db = GetDb(pair.Server);
        var userId = new NetUserId(Guid.NewGuid());
        var profile = new HumanoidCharacterProfile
        {
            Name = "Voice Test",
            Species = "Human",
            TTSVoice = "Aidar",
            TTSProfile = "vp_roundtrip",
        };

        await db.InitPrefsAsync(userId, profile);
        await db.SaveCharacterSlotAsync(userId, profile, 0);

        var prefs = await db.GetPlayerPreferencesAsync(userId);
        Assert.That(prefs, Is.Not.Null);
        Assert.That(prefs!.Profiles[0].TTSProfile, Is.EqualTo("vp_roundtrip"));
        Assert.That(prefs.Profiles[0].TTSVoice, Is.EqualTo("Aidar"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VoiceSlotAndCooldownJsonRoundTrips()
    {
        var pair = await PoolManager.GetServerClient();
        var db = GetDb(pair.Server);
        var userId = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(userId, new HumanoidCharacterProfile());

        const string data = "{\"Slots\":[{\"Slot\":0,\"Name\":\"Test\",\"VoiceId\":\"vp_abc\"}],\"LastRandomizedAt\":\"2026-01-01T00:00:00.0000000+00:00\",\"DraftVoiceId\":\"vd_abc\"}";
        await db.SaveTtsVoiceDataAsync(userId, data);

        Assert.That(await db.GetTtsVoiceDataAsync(userId), Is.EqualTo(data));

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task VoiceProfileTableIsOwnerScopedAndDraftExpiryIsEnforced()
    {
        var pair = await PoolManager.GetServerClient();
        var db = GetDb(pair.Server);
        var owner = new NetUserId(Guid.NewGuid());
        var other = new NetUserId(Guid.NewGuid());
        var voiceId = "vp_db_test";
        var now = DateTime.UtcNow;

        var draft = new DbVoiceProfile
        {
            VoiceId = voiceId,
            Owner = owner.UserId,
            Name = string.Empty,
            BaseSpeaker = "aidar",
            Sex = "Male",
            PitchSemitones = 1,
            Tempo = 1.03,
            WarmthDb = 1.5,
            BrightnessDb = -1,
            ResonanceDb = 0,
            IsDraft = true,
            CreatedAt = now,
            ExpiresAt = now.AddHours(1),
        };
        await db.AddVoiceProfileAsync(draft);

        var secondDraft = new DbVoiceProfile
        {
            VoiceId = "vd_db_test_second",
            Owner = owner.UserId,
            Name = "Второй временный голос",
            BaseSpeaker = "aidar",
            Sex = "Male",
            Tempo = 1,
            IsDraft = true,
            CreatedAt = now,
            ExpiresAt = now.AddHours(1),
        };
        await db.AddVoiceProfileAsync(secondDraft);

        var fetched = await db.GetVoiceProfileAsync(voiceId);
        Assert.That(fetched, Is.Not.Null);
        Assert.That(fetched!.Owner, Is.EqualTo(owner.UserId));
        Assert.That((await db.GetVoiceProfilesAsync(owner)).Count, Is.EqualTo(2),
            "multiple temporary cards can coexist for one account");

        draft.PitchSemitones = 2;
        Assert.That(await db.UpdateVoiceDraftAsync(owner, draft), Is.Not.Null);
        Assert.That((await db.GetVoiceProfileAsync(voiceId))!.PitchSemitones, Is.EqualTo(2));

        Assert.That(await db.RenameVoiceProfileAsync(owner, voiceId, "Renamed"), Is.True);
        Assert.That(await db.RenameVoiceProfileAsync(other, voiceId, "Stolen"), Is.False);
        Assert.That(await db.DeleteVoiceProfileAsync(other, voiceId), Is.False);

        var expired = new DbVoiceProfile
        {
            VoiceId = "vd_expired",
            Owner = owner.UserId,
            Name = string.Empty,
            BaseSpeaker = "aidar",
            Sex = "Male",
            Tempo = 1,
            IsDraft = true,
            CreatedAt = now.AddDays(-1),
            ExpiresAt = now.AddMinutes(-1),
        };
        await db.AddVoiceProfileAsync(expired);
        Assert.That(await db.DeleteExpiredVoiceDraftsAsync(now), Is.EqualTo(1));
        Assert.That(await db.GetVoiceProfileAsync(expired.VoiceId), Is.Null);

        Assert.That(await db.DeleteVoiceProfileAsync(owner, voiceId), Is.True);
        Assert.That(await db.GetVoiceProfileAsync(voiceId), Is.Null);

        await pair.CleanReturnAsync();
    }

}
