#nullable enable
using System;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.VoiceProfiles;
using Content.Server.Corvax.TTS;
using Content.Shared.Corvax.CCCVars;
using NUnit.Framework;
using Robust.Shared.Configuration;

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
    public async Task ClientCreatesProfileAndRendersAudioThroughTts()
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

        var api = Server.ResolveDependency<VoiceProfileApiClient>();
        var owner = "integration-" + Guid.NewGuid().ToString("N");

        var draftResult = await api.RandomDraftAsync(owner, "Male", null);
        Assert.That(draftResult.IsOk, Is.True, "TTS must create a random draft");
        var draft = draftResult.Value?.Profile;
        Assert.That(draft, Is.Not.Null);
        Assert.That(draft!.VoiceId, Does.StartWith("vd_"));

        var saveResult = await api.SaveDraftAsync(owner, draft.VoiceId, "Integration voice");
        Assert.That(saveResult.IsOk, Is.True, "TTS must save the draft");
        var saved = saveResult.Value?.Profile;
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved!.VoiceId, Does.StartWith("vp_"));

        var tts = Server.ResolveDependency<TTSManager>();
        var audio = await tts.ConvertTextToSpeech(
            "aidar",
            "<speak>Проверка интеграции.</speak>",
            string.Empty,
            saved.VoiceId);

        Assert.That(audio, Is.Not.Null);
        Assert.That(audio, Is.Not.Empty);
        Assert.That(audio![..4], Is.EqualTo(new byte[] { (byte) 'O', (byte) 'g', (byte) 'g', (byte) 'S' }));

        var deleteResult = await api.DeleteProfileAsync(owner, saved.VoiceId);
        Assert.That(deleteResult.IsOk, Is.True, "TTS must delete the profile");

        var fallbackAudio = await tts.ConvertTextToSpeech(
            "aidar",
            "<speak>Проверка резервного голоса.</speak>",
            string.Empty,
            saved.VoiceId);
        Assert.That(fallbackAudio, Is.Not.Null, "a deleted profile must fall back to the legacy speaker");
        Assert.That(fallbackAudio!.Length, Is.GreaterThan(4));

        await Server.WaitPost(() =>
        {
            cfg.SetCVar(CCCVars.TTSApiUrl, string.Empty);
            cfg.SetCVar(CCCVars.TTSApiToken, string.Empty);
            cfg.SetCVar(CCCVars.TTSEnabled, false);
        });
    }
}
