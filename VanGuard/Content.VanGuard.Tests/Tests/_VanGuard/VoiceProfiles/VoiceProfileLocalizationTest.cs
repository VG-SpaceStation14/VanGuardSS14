#nullable enable
using System.Threading.Tasks;
using Content.Client._VanGuard.VoiceProfiles;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

[TestFixture]
public sealed class VoiceProfileLocalizationTest : GameTest
{
    [Test]
    public async Task VoiceProfileKeysResolveAndTabBuilds()
    {
        await Client.WaitPost(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var keys = new[]
            {
                "humanoid-profile-editor-voice-panel-title",
                "humanoid-profile-editor-voice-panel-randomize",
                "humanoid-profile-editor-voice-panel-preview",
                "humanoid-profile-editor-voice-panel-sponsor-only",
                "humanoid-profile-editor-voice-panel-fine-tuning",
                "humanoid-profile-editor-voice-panel-public-id",
                "humanoid-profile-editor-voice-panel-public-id-placeholder",
                "humanoid-profile-editor-voice-panel-public-id-use",
                "tts-voice-profile-status-saved",
                "tts-voice-profile-cooldown",
                "tts-voice-profile-error-unavailable",
                "tts-voice-profile-error-storage",
                "tts-voice-profile-slots-count",
                "tts-base-voice-aidar",
            };

            foreach (var key in keys)
                Assert.That(loc.GetString(key), Is.Not.EqualTo(key), $"{key} is missing localization");

            using var tab = new VoiceProfileTab();
            Assert.That(tab, Is.Not.Null);
        });
    }
}
