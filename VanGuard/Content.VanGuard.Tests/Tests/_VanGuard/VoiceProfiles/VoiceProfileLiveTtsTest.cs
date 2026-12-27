#nullable enable
using System;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server._VanGuard.VoiceProfiles;
using Content.Server.Corvax.TTS;
using Content.Shared.Corvax.CCCVars;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

/// <summary>
///     Opt-in cross-process check against a real VanGuard.TTS instance.
///     Set VG_TTS_LIVE_URL=http://127.0.0.1:5050 (the TTS API_TOKEN must be "test").
///     CI without a TTS process skips this test.
/// </summary>
[TestFixture]
public sealed class VoiceProfileLiveTtsTest : GameTest
{
    [Test]
    public async Task ServerResolvesStoredRecipeAndRendersAudioThroughTts()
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
        var recipe = VoiceProfileRandomizer.RandomRecipe("Male", new Random(1234));
        var stored = new DbVoiceProfile
        {
            VoiceId = VoiceProfileIdGenerator.NewProfileId(),
            Owner = owner.UserId,
            Name = "Integration voice",
            BaseSpeaker = recipe.BaseSpeaker,
            Sex = recipe.Sex,
            PitchSemitones = recipe.PitchSemitones,
            Tempo = recipe.Tempo,
            WarmthDb = recipe.WarmthDb,
            BrightnessDb = recipe.BrightnessDb,
            ResonanceDb = recipe.ResonanceDb,
            IsDraft = false,
            CreatedAt = DateTime.UtcNow,
        };

        var db = Server.ResolveDependency<IServerDbManager>();
        await db.AddVoiceProfileAsync(stored);

        try
        {
            var systems = Server.ResolveDependency<IEntitySystemManager>();
            var profiles = systems.GetEntitySystem<VoiceProfileSystem>();
            var resolved = await profiles.GetRecipeAsync(stored.VoiceId);
            Assert.That(resolved, Is.Not.Null, "SS14 must resolve the stored main-database recipe");

            var tts = Server.ResolveDependency<TTSManager>();
            var audio = await tts.ConvertTextToSpeech(
                "aidar",
                "<speak>Проверка интеграции.</speak>",
                string.Empty,
                stored.VoiceId,
                resolved);

            Assert.That(audio, Is.Not.Null);
            Assert.That(audio, Is.Not.Empty);
            Assert.That(audio![..4], Is.EqualTo(new byte[] { (byte) 'O', (byte) 'g', (byte) 'g', (byte) 'S' }));
        }
        finally
        {
            await db.DeleteVoiceProfileAsync(owner, stored.VoiceId);
            await Server.WaitPost(() =>
            {
                cfg.SetCVar(CCCVars.TTSApiUrl, string.Empty);
                cfg.SetCVar(CCCVars.TTSApiToken, string.Empty);
                cfg.SetCVar(CCCVars.TTSEnabled, false);
            });
        }
    }
}
