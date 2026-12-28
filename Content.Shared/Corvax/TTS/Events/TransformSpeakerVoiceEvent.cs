using Content.Shared.Inventory;

namespace Content.Shared.Corvax.TTS;

public sealed class TransformSpeakerVoiceEvent : EntityEventArgs, IInventoryRelayEvent
{
    public SlotFlags TargetSlots => SlotFlags.MASK;
    public EntityUid Sender;
    public string VoiceId;

    // VG-Tweak Start: masks and other overrides must suppress a custom profile
    // as well as replace the legacy prototype.
    public bool OverridesProfile;
    // VG-Tweak End

    public TransformSpeakerVoiceEvent(EntityUid sender, string voiceId)
    {
        Sender = sender;
        VoiceId = voiceId;
    }

}
