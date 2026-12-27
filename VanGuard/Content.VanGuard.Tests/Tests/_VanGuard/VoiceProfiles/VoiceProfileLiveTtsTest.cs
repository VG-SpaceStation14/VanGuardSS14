#nullable enable
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.VoiceProfiles;
using Content.Server.Corvax.TTS;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Corvax.CCCVars;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Log;
using Robust.Shared.Serialization.Manager;
using Robust.UnitTesting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

/// <summary>
///     Opt-in cross-process check against a real VanGuard.TTS instance.
///     Set VG_TTS_LIVE_URL=http://127.0.0.1:5050 (the TTS API_TOKEN must be "test"
///     and its SS14_LOOKUP_URL must point at the SS14 lookup port, default 5055).
/// </summary>
[TestFixture]
public sealed class VoiceProfileLiveTtsTest : GameTest
{
    [Test]
    public async Task ServerOwnsVoiceRecipeAndTtsResolvesItByVoiceId()
    {
        var baseUrl = Environment.GetEnvironmentVariable("VG_TTS_LIVE_URL");
        if (string.IsNullOrWhiteSpace(baseUrl))
            Assert.Ignore("VG_TTS_LIVE_URL is not set; live cross-process TTS test skipped");

        var cfg = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitPost(() =>
        {
            cfg.SetCVar(CCCVars.TTSEnabled, true);
            cfg.SetCVar(CCCVars.TTSApiUrl, baseUrl.TrimEnd('/') + "/tts");
            cfg.SetCVar(CCCVars.TTSApiToken, "test");
        });

        var owner = new NetUserId(Guid.NewGuid());
        var profile = new HumanoidCharacterProfile
        {
            Name = "Live Voice",
            Species = "Human",
            TTSVoice = "Aidar",
        }.WithSex(Sex.Male);

        var db = Server.ResolveDependency<IServerDbManager>();
        var prefs = await db.InitPrefsAsync(owner, profile, default);
        var recipe = VoiceProfileRandomizer.RandomRecipe("Male", new Random(1234));
        var voiceId = VoiceProfileIdGenerator.NewPersonalId();
        Assert.That(
            await db.UpdateCharacterVoiceAsync(
                prefs.Profiles[0].Id,
                voiceId,
                "Integration voice",
                recipe,
                DateTime.UtcNow),
            Is.True);

        var tts = Server.ResolveDependency<TTSManager>();
        try
        {
            var manager = Server.ResolveDependency<VoiceProfileManager>();
            var resolved = await manager.LookupVoiceAsync(voiceId);
            Assert.That(resolved, Is.Not.Null, "SS14 must resolve its own personal voice recipe");
            Assert.That(resolved!.Value.VoiceId, Is.EqualTo(voiceId));

            // Direct TTS preview exercises the SS14 internal lookup without the
            // SS14 legacy-speaker fallback hiding a lookup failure.
            using var http = new HttpClient();
            using var preview = await http.PostAsJsonAsync(
                baseUrl.TrimEnd('/') + "/api/v1/preview",
                new { voice_id = voiceId, text = "Проверка интеграции.", api_token = "test" });
            var previewBody = await preview.Content.ReadAsStringAsync();
            Assert.That(preview.IsSuccessStatusCode, Is.True, previewBody);
            Assert.That(previewBody, Does.Contain("\"audio\""));

            // The first preview populated the TTS in-memory recipe cache.  A
            // recipe change must invalidate that cache and produce new audio.
            var updatedRecipe = VoiceProfileRecipeRules.Clone(recipe);
            updatedRecipe.PitchSemitones = updatedRecipe.PitchSemitones >= 0 ? -2f : 2f;
            Assert.That(await manager.UpdatePersonalRecipeAsync(owner, 0, updatedRecipe), Is.Not.Null);
            using var previewAfterChange = await http.PostAsJsonAsync(
                baseUrl.TrimEnd('/') + "/api/v1/preview",
                new { voice_id = voiceId, text = "Проверка интеграции.", api_token = "test" });
            var changedBody = await previewAfterChange.Content.ReadAsStringAsync();
            Assert.That(previewAfterChange.IsSuccessStatusCode, Is.True, changedBody);
            Assert.That(changedBody, Is.Not.EqualTo(previewBody),
                "the TTS recipe cache must be invalidated after a personal recipe change");

            var audio = await tts.ConvertTextToSpeech(
                "aidar",
                "<speak>Проверка интеграции.</speak>",
                string.Empty,
                voiceId);

            Assert.That(audio, Is.Not.Null);
            Assert.That(audio, Is.Not.Empty);
            Assert.That(audio![..4], Is.EqualTo(new byte[] { (byte) 'O', (byte) 'g', (byte) 'g', (byte) 'S' }));
        }
        finally
        {
            await tts.InvalidateVoiceCacheAsync(voiceId);
            await Server.WaitPost(() =>
            {
                cfg.SetCVar(CCCVars.TTSApiUrl, string.Empty);
                cfg.SetCVar(CCCVars.TTSApiToken, string.Empty);
                cfg.SetCVar(CCCVars.TTSEnabled, false);
            });
        }
    }
}
