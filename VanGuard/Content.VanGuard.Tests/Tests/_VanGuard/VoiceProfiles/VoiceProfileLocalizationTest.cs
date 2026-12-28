#nullable enable
using System;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._VanGuard.VoiceProfiles;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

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
                "humanoid-profile-editor-randomize-voice-button",
                "tts-voice-profile-voice-type",
                "tts-voice-profile-voice-type-value",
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
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Baya" }
                .WithSex(Sex.Female)
                .WithVoice(new ProtoId<EmoteSoundsPrototype>("FemaleHuman")));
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
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Baya" }
                .WithSex(Sex.Female)
                .WithVoice(new ProtoId<EmoteSoundsPrototype>("FemaleHuman")));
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

    [Test]
    public async Task VoiceTypeSliderOffersSexMatchedLegacyTypes()
    {
        await Client.WaitPost(() =>
        {
            AssertTypeSlider(Sex.Male, "Male", "MaleHuman", 10);
            AssertTypeSlider(Sex.Female, "Female", "FemaleHuman", 15);
            AssertTypeSlider(Sex.Unsexed, "Male", "UnisexArachnid", 10, "Arachnid");
            AssertTypeSlider(Sex.Unsexed, "Female", "UnisexArachnid", 15, "Arachnid");
        });

        void AssertTypeSlider(Sex sex, string voiceSex, string voicePrototype, float expectedMax, string species = "Human")
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile
            {
                Species = species,
                TTSVoice = voiceSex == "Female" ? "Baya" : "Aidar",
            }.WithSex(sex).WithVoice(new ProtoId<EmoteSoundsPrototype>(voicePrototype)));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                FineTuning = true,
                MaxSlots = 2,
                UsedSlots = 0,
                Personal = Personal("Личный голос", "pv_test", voiceSex),
            });

            var slider = tab.FindControl<Slider>("VoiceTypeSlider");
            Assert.Multiple(() =>
            {
                Assert.That(slider.MaxValue, Is.EqualTo(expectedMax));
                Assert.That(slider.Disabled, Is.False);
                Assert.That(tab.FindControl<Label>("VoiceTypeValueLabel").Text,
                    Does.EndWith($"/ {expectedMax}"));
            });

            var typeRow = (Control?) tab.FindControl<Control>("VoiceTypeRow");
            var insideTuning = false;
            while (typeRow != null)
            {
                if (typeRow.Name == "SponsorPanel")
                    insideTuning = true;
                typeRow = typeRow.Parent;
            }

            Assert.That(insideTuning, Is.True, "the voice type belongs to fine tuning, not the preset header");
        }
    }

    [Test]
    public async Task VoiceTypeSelectionSurvivesVoiceTabRefresh()
    {
        await Client.WaitPost(() =>
        {
            var profile = new HumanoidCharacterProfile { TTSVoice = "Aidar" }
                .WithSex(Sex.Male)
                .WithVoice(new ProtoId<EmoteSoundsPrototype>("MaleHuman"));
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(profile);
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                FineTuning = true,
                MaxSlots = 2,
                UsedSlots = 0,
                Personal = Personal("Личный голос", "pv_test", "Male"),
            });

            var slider = tab.FindControl<Slider>("VoiceTypeSlider");
            slider.Value = 7;
            Assert.That(tab.FindControl<Label>("VoiceTypeValueLabel").Text, Does.StartWith("7 /"));
            var pitchSlider = tab.FindControl<Slider>("PitchSlider");
            var legacyPitch = VoiceProfileLegacyVoiceTypes.ForSex("Male").ElementAt(6).PitchSemitones;
            var snappedPitch = pitchSlider.MinValue +
                MathF.Round((legacyPitch - pitchSlider.MinValue) / pitchSlider.Step) * pitchSlider.Step;
            Assert.That(pitchSlider.Value, Is.EqualTo(snappedPitch),
                "choosing a legacy type must stage its pitch with the tuning controls");

            // The character editor refreshes the tuning controls when profile
            // controls change. That must not snap the chosen type back.
            var updateTuning = typeof(VoiceProfileTab).GetMethod(
                "UpdateTuning",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(updateTuning, Is.Not.Null);
            updateTuning!.Invoke(tab, null);
            Assert.That(slider.Value, Is.EqualTo(7));
            Assert.That(tab.FindControl<Label>("VoiceTypeValueLabel").Text, Does.StartWith("7 /"));
        });
    }

    [Test]
    public async Task CurrentVoiceCardIsOutsideTheScrollingPresetArea()
    {
        await Client.WaitPost(() =>
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Baya" }
                .WithSex(Sex.Female)
                .WithVoice(new ProtoId<EmoteSoundsPrototype>("FemaleHuman")));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                MaxSlots = 2,
                UsedSlots = 0,
                Personal = Personal("Личный голос", "pv_test", "Female"),
            });

            var control = (Control?) tab.FindControl<Label>("CurrentVoiceLabel");
            var insideScroll = false;
            while (control != null)
            {
                if (control is ScrollContainer)
                    insideScroll = true;
                control = control.Parent;
            }

            Assert.That(insideScroll, Is.False, "the current voice card must stay pinned above the scroll area");

            var savedInsideScroll = false;
            var saved = (Control?) tab.FindControl<Control>("SavedSection");
            while (saved != null)
            {
                if (saved is ScrollContainer)
                    savedInsideScroll = true;
                saved = saved.Parent;
            }

            Assert.That(savedInsideScroll, Is.True, "the preset management must remain in the scroll area");
        });
    }

    [Test]
    public async Task VoiceSexSwitchesFollowCharacterSexAndCurrentVoice()
    {
        await Client.WaitPost(() =>
        {
            AssertSwitches(Sex.Male, "Male", maleEnabled: true, femaleEnabled: false);
            AssertSwitches(Sex.Female, "Female", maleEnabled: false, femaleEnabled: true);
            AssertSwitches(Sex.Unsexed, "Male", maleEnabled: true, femaleEnabled: true);
            AssertSwitches(Sex.Unsexed, "Female", maleEnabled: true, femaleEnabled: true);
        });

        void AssertSwitches(Sex characterSex, string voiceSex, bool maleEnabled, bool femaleEnabled)
        {
            using var tab = new VoiceProfileTab();
            tab.UpdateProfile(new HumanoidCharacterProfile { TTSVoice = "Aidar" }.WithSex(characterSex));
            ApplyState(tab, new VoiceProfileStateEvent
            {
                Enabled = true,
                MaxSlots = 0,
                Personal = Personal("Личный голос", "pv_test", voiceSex),
            });

            var male = tab.FindControl<Button>("VoiceMaleButton");
            var female = tab.FindControl<Button>("VoiceFemaleButton");
            Assert.Multiple(() =>
            {
                Assert.That(male.Disabled, Is.EqualTo(!maleEnabled));
                Assert.That(female.Disabled, Is.EqualTo(!femaleEnabled));
                Assert.That(male.Pressed, Is.EqualTo(voiceSex == "Male"));
                Assert.That(female.Pressed, Is.EqualTo(voiceSex == "Female"));
                Assert.That(male.StyleClasses.Contains("vg-primary"), Is.EqualTo(voiceSex == "Male" && maleEnabled));
                Assert.That(female.StyleClasses.Contains("vg-primary"), Is.EqualTo(voiceSex == "Female" && femaleEnabled));
            });
        }
    }

    [Test]
    public async Task VoiceRandomizerParameterCanBeLockedAndMatchesOtherRows()
    {
        await Client.WaitPost(() =>
        {
            var button = new RandomizeLockButton
            {
                For = HumanoidCharacterProfile.RandomizeCfg.Voice,
            };

            Assert.That(HumanoidCharacterProfile.RandomizeConfigAll.HasFlag(HumanoidCharacterProfile.RandomizeCfg.Voice),
                Is.True, "the Voice parameter must participate by default");
            Assert.That(RandomizeLockButton.RandomizeCfg.HasFlag(HumanoidCharacterProfile.RandomizeCfg.Voice),
                Is.True);
            Assert.Throws<ArgumentException>(() => button.FindControl<TextureRect>("ParameterIcon"),
                "the randomizer row must be text-only like the other parameters");

            var toggle = typeof(RandomizeLockButton).GetMethod("HandleToggle", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(toggle, Is.Not.Null);
            toggle!.Invoke(button, new object[] { true });
            Assert.That(RandomizeLockButton.RandomizeCfg.HasFlag(HumanoidCharacterProfile.RandomizeCfg.Voice),
                Is.False, "locking the Voice parameter must exclude it from general randomization");
            toggle.Invoke(button, new object[] { false });
            Assert.That(RandomizeLockButton.RandomizeCfg.HasFlag(HumanoidCharacterProfile.RandomizeCfg.Voice),
                Is.True);
        });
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
