#nullable enable
using System;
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
                "humanoid-profile-editor-voice-panel-presets",
                "humanoid-profile-editor-voice-panel-save-current",
                "humanoid-profile-editor-voice-panel-sponsor-closed-title",
                "humanoid-profile-editor-voice-panel-sponsor-closed-description",
                "humanoid-profile-editor-voice-panel-fine-tuning",
                "tts-voice-profile-status-saved",
                "tts-voice-profile-personal-details",
                "tts-voice-profile-preview",
                "tts-voice-profile-use",
                "tts-voice-profile-saved-badge",
                "tts-voice-profile-rename",
                "tts-voice-profile-delete",
                "tts-voice-profile-save-disabled-sponsor",
                "tts-voice-profile-save-disabled-full",
                "tts-voice-profile-slots-count",
                "tts-voice-profile-error-sex-mismatch",
                "tts-voice-profile-error-personal",
                "tts-voice-profile-error-preset",
                "tts-voice-profile-error-storage",
            };

            foreach (var key in keys)
                Assert.That(loc.GetString(key), Is.Not.EqualTo(key), $"{key} is missing localization");

            using var tab = new VoiceProfileTab();
            Assert.That(tab, Is.Not.Null);
        });
    }

    [Test]
    public async Task OrdinaryPlayersSeeOnePersonalVoiceAndOnlyTheClosedLayer()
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
                Personal = Personal("Бархат ночи", "pv_test", "Male"),
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Label>("CurrentVoiceLabel").Text, Is.EqualTo("Бархат ночи"));
                Assert.That(tab.FindControl<Control>("SavedSection")!.Visible, Is.False,
                    "ordinary players must not see sponsor slots");
                Assert.That(tab.FindControl<Control>("SponsorLockPanel")!.Visible, Is.True,
                    "ordinary players must see the closed lower panel");
                Assert.That(tab.FindControl<Control>("SponsorPanel")!.Visible, Is.False,
                    "ordinary players must not see tuning controls");
                Assert.Throws<ArgumentException>(() => tab.FindControl<Control>("DraftsSection"),
                    "the old temporary voice list must not exist");
            });
        });
    }

    [Test]
    public async Task SponsorsSeePersonalVoiceAndIndependentPresetCards()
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
                Personal = Personal("Личный голос", "pv_test", "Female"),
                Slots = new[]
                {
                    new VoiceProfileSlotData
                    {
                        Slot = 0,
                        Name = "Старый пресет",
                        VoiceId = "vp_test",
                        Sex = "Female",
                    },
                },
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Label>("CurrentVoiceLabel").Text, Is.EqualTo("Личный голос"));
                Assert.That(tab.FindControl<Control>("SavedSection")!.Visible, Is.True);
                Assert.That(tab.FindControl<Control>("SponsorPanel")!.Visible, Is.True);
                Assert.That(tab.FindControl<Control>("SponsorLockPanel")!.Visible, Is.False);
                Assert.That(tab.FindControl<BoxContainer>("SlotsContainer")!.ChildCount, Is.EqualTo(1),
                    "the preset library is separate from the one personal voice");
                Assert.That(tab.FindControl<Button>("SaveCurrentButton")!.Disabled, Is.False);
                Assert.That(FindDescendant<Button>(tab, "PresetUseButton")!.Disabled, Is.False);
            });
        });
    }

    [Test]
    public async Task SponsorCannotSaveWhenAllPresetSlotsAreFull()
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
                UsedSlots = 2,
                Personal = Personal("Личный голос", "pv_test", "Female"),
                Slots = new[]
                {
                    new VoiceProfileSlotData { Slot = 0, Name = "Первый", VoiceId = "vp_1", Sex = "Female" },
                    new VoiceProfileSlotData { Slot = 1, Name = "Второй", VoiceId = "vp_2", Sex = "Female" },
                },
            });

            Assert.Multiple(() =>
            {
                Assert.That(tab.FindControl<Button>("SaveCurrentButton")!.Disabled, Is.True);
                Assert.That(tab.FindControl<Control>("SaveCurrentHint")!.Visible, Is.True);
                Assert.That(tab.FindControl<Label>("SlotsCountLabel").Text, Does.Contain("2"));
            });
        });
    }

    [Test]
    public async Task PresetOfTheOppositeSexCannotBeApplied()
    {
        await Client.WaitPost(() =>
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Aidar" }.WithSex(Sex.Male));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                FineTuning = true,
                MaxSlots = 2,
                UsedSlots = 1,
                Personal = Personal("Мужской личный", "pv_test", "Male"),
                Slots = new[]
                {
                    new VoiceProfileSlotData { Slot = 0, Name = "Женский пресет", VoiceId = "vp_test", Sex = "Female" },
                },
            });

            var use = FindDescendant<Button>(tab, "PresetUseButton")!;
            Assert.Multiple(() =>
            {
                Assert.That(use.Disabled, Is.True);
                Assert.That(use.ToolTip, Is.Not.Null.And.Not.Empty);
            });
        });
    }

    private static T? FindDescendant<T>(Control root, string name) where T : Control
    {
        if (root.Name == name && root is T match)
            return match;

        foreach (var child in root.Children)
        {
            var found = FindDescendant<T>(child, name);
            if (found != null)
                return found;
        }

        return null;
    }

    private static VoiceProfilePersonalData Personal(string name, string voiceId, string sex)
    {
        return new VoiceProfilePersonalData
        {
            VoiceId = voiceId,
            Name = name,
            Recipe = new VoiceProfileRecipeData
            {
                BaseSpeaker = sex == "Female" ? "baya" : "aidar",
                Sex = sex,
            },
        };
    }

    private static void ApplyState(VoiceProfileTab tab, VoiceProfileStateEvent state)
    {
        var method = typeof(VoiceProfileTab).GetMethod("OnState", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(method, Is.Not.Null);
        method!.Invoke(tab, new object[] { state });
    }
}
