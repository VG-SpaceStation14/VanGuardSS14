#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.VoiceProfiles;
using Content.Server.Database;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

[TestFixture]
public sealed class VoiceProfileLookupEndpointTest : GameTest
{
    [Test]
    public async Task InternalLookupServesRecipeWithTokenAndRejectsUnknownOrUnauthorized()
    {
        const int port = 5056;
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var db = Server.ResolveDependency<IServerDbManager>();
        var manager = Server.ResolveDependency<VoiceProfileManager>();
        var userId = new NetUserId(Guid.NewGuid());

        var profile = new HumanoidCharacterProfile
        {
            Name = "Lookup Test",
            Species = "Human",
            TTSVoice = "Aidar",
        }.WithSex(Sex.Male);
        await db.InitPrefsAsync(userId, profile, default);
        var personal = (await manager.EnsurePersonalVoiceAsync(userId, 0))!.Value.Personal;

        await Server.WaitPost(() =>
        {
            cfg.SetCVar(CCCVars.TTSApiToken, "test");
            cfg.SetCVar(CCCVars.TTSLookupPort, port);
            cfg.SetCVar(CCCVars.TTSEnabled, true);
        });

        try
        {
            using var http = new HttpClient();
            var url = $"http://127.0.0.1:{port}/internal/voices/{personal.VoiceId}";

            using var unauthorized = await http.GetAsync(url);
            Assert.That(unauthorized.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

            using var missing = await SendAsync(http, url.Replace(personal.VoiceId, "pv_missing"), "test");
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

            using var ok = await SendAsync(http, url, "test");
            Assert.That(ok.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var doc = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
            Assert.Multiple(() =>
            {
                Assert.That(doc.RootElement.GetProperty("voice_id").GetString(), Is.EqualTo(personal.VoiceId));
                Assert.That(doc.RootElement.GetProperty("recipe").GetProperty("sex").GetString(), Is.EqualTo("Male"));
                Assert.That(doc.RootElement.GetProperty("recipe").GetProperty("base_speaker").GetString(),
                    Is.EqualTo(personal.Recipe.BaseSpeaker));
                Assert.That(doc.RootElement.TryGetProperty("owner", out _), Is.False,
                    "the lookup must not expose account data");
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                cfg.SetCVar(CCCVars.TTSEnabled, false);
                cfg.SetCVar(CCCVars.TTSLookupPort, 5055);
                cfg.SetCVar(CCCVars.TTSApiToken, string.Empty);
            });
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient http, string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request);
    }
}
