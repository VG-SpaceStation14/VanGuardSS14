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
}
