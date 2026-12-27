#nullable enable
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._VanGuard.VoiceProfiles;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
                "humanoid-profile-editor-voice-panel-temporary",
                "humanoid-profile-editor-voice-panel-saved",
                "humanoid-profile-editor-voice-panel-male",
                "humanoid-profile-editor-voice-panel-female",
                "humanoid-profile-editor-voice-panel-sex-locked",
                "humanoid-profile-editor-voice-panel-sponsor-closed-title",
                "humanoid-profile-editor-voice-panel-sponsor-closed-description",
                "humanoid-profile-editor-voice-panel-fine-tuning",
                "tts-voice-profile-status-saved",
                "tts-voice-profile-temporary-badge",
                "tts-voice-profile-saved-badge",
                "tts-voice-profile-preview",
                "tts-voice-profile-use",
                "tts-voice-profile-save",
                "tts-voice-profile-delete",
                "tts-voice-profile-current-details",
                "tts-voice-profile-fine-tune-target",
                "tts-voice-profile-error-sex-mismatch",
                "tts-voice-profile-error-draft-limit",
                "tts-voice-profile-error-storage",
                "tts-voice-profile-slots-count",
            };

            foreach (var key in keys)
                Assert.That(loc.GetString(key), Is.Not.EqualTo(key), $"{key} is missing localization");

            using var tab = new VoiceProfileTab();
            Assert.That(tab, Is.Not.Null);
        });
    }
    [Test]
    public async Task OrdinaryPlayersSeeOnlyTheClosedLayerAndNoSlots()
    {
        await Client.WaitPost(() =>
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Aidar" }.WithSex(Sex.Male));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                FineTuning = false,
                MaxSlots = 0,
                UsedSlots = 0,
                MaxDrafts = 8,
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Control>("SavedSection")!.Visible, Is.False,
                    "ordinary players must not see a slot grid");
                Assert.That(tab.FindControl<Control>("DraftsSection")!.Visible, Is.False,
                    "there are no temporary cards to show");
                Assert.That(tab.FindControl<Control>("SponsorLockPanel")!.Visible, Is.True,
                    "ordinary players must see the closed lower panel");
                Assert.That(tab.FindControl<Control>("SponsorPanel")!.Visible, Is.False,
                    "ordinary players must not see tuning controls");
            });
        });
    }

    [Test]
    public async Task SponsorsSeeTheirSlotsAndTuningPanel()
    {
        await Client.WaitPost(() =>
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Baya" }.WithSex(Sex.Female));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                FineTuning = true,
                MaxSlots = 2,
                UsedSlots = 0,
                MaxDrafts = 8,
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Control>("SavedSection")!.Visible, Is.True,
                    "sponsors must see their available voice slots");
                Assert.That(tab.FindControl<Control>("SponsorPanel")!.Visible, Is.True,
                    "sponsors must see the tuning panel");
                Assert.That(tab.FindControl<Control>("SponsorLockPanel")!.Visible, Is.False,
                    "sponsors must not see the closed layer");
            });
        });
    }


    [Test]
    public async Task SexButtonsForcedByCharacterSex()
    {
        await Client.WaitPost(() =>
        {
            AssertSexButtons(Sex.Male, maleEnabled: true, femaleEnabled: false);
            AssertSexButtons(Sex.Female, maleEnabled: false, femaleEnabled: true);
            AssertSexButtons(Sex.Unsexed, maleEnabled: true, femaleEnabled: true);
        });

        void AssertSexButtons(Sex sex, bool maleEnabled, bool femaleEnabled)
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Aidar" }.WithSex(sex));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                MaxSlots = 0,
                MaxDrafts = 8,
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Button>("MaleButton")!.Disabled, Is.EqualTo(!maleEnabled));
                Assert.That(tab.FindControl<Button>("FemaleButton")!.Disabled, Is.EqualTo(!femaleEnabled));
            });
        }
    }

    [Test]
    public async Task DraftCardsShowTheSaveRestrictionForAnOrdinaryPlayer()
    {
        await Client.WaitPost(() =>
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Aidar" }.WithSex(Sex.Male));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                FineTuning = false,
                MaxSlots = 0,
                UsedSlots = 0,
                MaxDrafts = 8,
                Drafts = new[]
                {
                    new VoiceProfileDraftData
                    {
                        VoiceId = "vd_test",
                        Name = "Бархат ночи",
                        Recipe = new VoiceProfileRecipeData { BaseSpeaker = "aidar", Sex = "Male" },
                    },
                },
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Control>("DraftsSection")!.Visible, Is.True);
                Assert.That(tab.FindControl<BoxContainer>("DraftsContainer")!.ChildCount, Is.EqualTo(1));
                Assert.That(tab.FindControl<Control>("DraftsSaveHint")!.Visible, Is.True,
                    "the save restriction must be explained next to the temporary card");
                Assert.That(tab.FindControl<Control>("SavedSection")!.Visible, Is.False);
            });
        });
    }

    [Test]
    public async Task SponsorSeesSeparateSavedAndFreeSlotCards()
    {
        await Client.WaitPost(() =>
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Baya" }.WithSex(Sex.Female));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                FineTuning = true,
                MaxSlots = 2,
                UsedSlots = 1,
                MaxDrafts = 8,
                Slots = new[]
                {
                    new VoiceProfileSlotData { Slot = 0, Name = "Свет зари", VoiceId = "vp_test", Sex = "Female" },
                },
                Drafts = new[]
                {
                    new VoiceProfileDraftData
                    {
                        VoiceId = "vd_test",
                        Name = "Бархат ночи",
                        Recipe = new VoiceProfileRecipeData { BaseSpeaker = "baya", Sex = "Female" },
                    },
                },
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Control>("DraftsSection")!.Visible, Is.True);
                Assert.That(tab.FindControl<BoxContainer>("DraftsContainer")!.ChildCount, Is.EqualTo(1));
                Assert.That(tab.FindControl<Control>("SavedSection")!.Visible, Is.True);
                Assert.That(tab.FindControl<BoxContainer>("SlotsContainer")!.ChildCount, Is.EqualTo(2),
                    "one saved card and one free slot must be shown for a sponsor");
            });
        });
    }

    private static void ApplyState(VoiceProfileTab tab, VoiceProfileStateEvent state)
    {
        var method = typeof(VoiceProfileTab).GetMethod("OnState", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(method, Is.Not.Null);
        method!.Invoke(tab, new object[] { state });
    }

}
