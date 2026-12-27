#nullable enable
using Content.Server._VanGuard.VoiceProfiles;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._VanGuard.VoiceProfiles;

[TestFixture]
public sealed class VoiceProfilePolicyTest
{
    [Test]
    public void SponsorVoiceSlotsMatchExistingTierBenefits()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceProfilePolicy.GetSlots(0), Is.EqualTo(0));
            Assert.That(VoiceProfilePolicy.GetSlots(1), Is.EqualTo(2));
            Assert.That(VoiceProfilePolicy.GetSlots(2), Is.EqualTo(5));
            Assert.That(VoiceProfilePolicy.GetSlots(3), Is.EqualTo(10));
        });
    }

    [Test]
    public void VoiceGenerationFollowsCharacterSex()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceProfilePolicy.CanGenerateSex(Sex.Male, "Male"), Is.True);
            Assert.That(VoiceProfilePolicy.CanGenerateSex(Sex.Male, "Female"), Is.False);
            Assert.That(VoiceProfilePolicy.CanGenerateSex(Sex.Female, "Female"), Is.True);
            Assert.That(VoiceProfilePolicy.CanGenerateSex(Sex.Female, "Male"), Is.False);
            Assert.That(VoiceProfilePolicy.CanGenerateSex(Sex.Unsexed, "Male"), Is.True);
            Assert.That(VoiceProfilePolicy.CanGenerateSex(Sex.Unsexed, "Female"), Is.True);
            Assert.That(VoiceProfilePolicy.CanGenerateSex(Sex.Unsexed, "Unknown"), Is.False);
        });
    }

    [Test]
    public void FineTuningAndSponsorOnlyPreviewAreSponsorOnly()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceProfilePolicy.CanFineTune(0), Is.False);
            Assert.That(VoiceProfilePolicy.CanFineTune(1), Is.True);
            Assert.That(VoiceProfilePolicy.CanUseSponsorOnlyVoice(0), Is.False);
            Assert.That(VoiceProfilePolicy.CanUseSponsorOnlyVoice(1), Is.True);
        });
    }

    [Test]
    public void CharacterProfileCarriesVoiceIdWithoutChangingLegacyFallback()
    {
        var profile = new HumanoidCharacterProfile
        {
            TTSVoice = "Eugene",
            TTSProfile = "vp_test123",
        };

        var copy = new HumanoidCharacterProfile(profile);

        Assert.Multiple(() =>
        {
            Assert.That(copy.TTSProfile, Is.EqualTo("vp_test123"));
            Assert.That(copy.TTSVoice, Is.EqualTo("Eugene"));
        });
    }

    [Test]
    public void SlotCapacityBlocksNewSavesAndReplacementOnlyOverLimit()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceProfilePolicy.CanCreateSlot(1, 2), Is.True);
            Assert.That(VoiceProfilePolicy.CanCreateSlot(2, 2), Is.False);
            Assert.That(VoiceProfilePolicy.CanCreateSlot(0, 0), Is.False);
            Assert.That(VoiceProfilePolicy.CanReplaceSlot(2, 2), Is.True);
            Assert.That(VoiceProfilePolicy.CanReplaceSlot(3, 2), Is.False);
        });
    }

    [Test]
    public void SlotAllocationFindsLowestFreeSlotAndHandlesDowngrade()
    {
        var data = new VoiceProfileAccountData();
        data.Slots.Add(new StoredVoiceProfileSlot { Slot = 0, VoiceId = "vp_a" });
        data.Slots.Add(new StoredVoiceProfileSlot { Slot = 2, VoiceId = "vp_b" });

        Assert.Multiple(() =>
        {
            Assert.That(data.LowestFreeSlot(3), Is.EqualTo(1));
            Assert.That(data.LowestFreeSlot(2), Is.EqualTo(1));
            Assert.That(data.LowestFreeSlot(1), Is.EqualTo(-1));
            Assert.That(data.FindSlot(2)?.VoiceId, Is.EqualTo("vp_b"));
        });
    }

    [Test]
    public void ProfileIdsAreDetectedSeparatelyFromLegacySpeakers()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceProfileIds.IsProfile("vp_abc"), Is.True);
            Assert.That(VoiceProfileIds.IsProfile("vd_abc"), Is.True);
            Assert.That(VoiceProfileIds.IsProfile("aidar"), Is.False);
            Assert.That(VoiceProfileIds.IsProfile(null), Is.False);
        });
    }
}
