// VG-Tweak Start: voice profiles
using Content.Corvax.Interfaces.Shared;
using Content.Server._VanGuard.VoiceProfiles;
// VG-Tweak End
using Content.Shared.Corvax.TTS;
using Content.Shared.Implants;
using Content.Shared.Inventory;
using Content.Shared.VoiceMask;
using Robust.Server.Player;

namespace Content.Server.VoiceMask;

public partial class VoiceMaskSystem
{
    // VG-Tweak Start: server-side sponsor checks for SponsorOnly voice
    // prototypes.  The voice mask is not allowed to bypass the tier check.
    [Dependency] private IPlayerManager _voiceProfilePlayers = default!;
    [Dependency] private ISharedSponsorsManager _voiceProfileSponsors = default!;
    // VG-Tweak End

    [SubscribeLocalEvent]
    private void OnChangeVoice(Entity<VoiceMaskComponent> entity, ref VoiceMaskChangeVoiceMessage msg)
    {
        if (msg.Voice is { } id && !ProtoMan.HasIndex<TTSVoicePrototype>(id))
            return;

        // VG-Tweak Start
        if (msg.Voice is { } voiceId
            && ProtoMan.Index<TTSVoicePrototype>(voiceId).SponsorOnly
            && (!_voiceProfilePlayers.TryGetSessionByEntity(msg.Actor, out var session)
                || !VoiceProfilePolicy.CanUseSponsorOnlyVoice(
                    _voiceProfileSponsors.GetServerTier(session.UserId))))
        {
            return;
        }
        // VG-Tweak End

        entity.Comp.VoiceId = msg.Voice;

        _popupSystem.PopupEntity(Loc.GetString("voice-mask-voice-popup-success"), entity);

        UpdateUI(entity);
    }

    [SubscribeLocalEvent]
    private void OnSpeakerVoiceTransform(EntityUid uid, VoiceMaskComponent component, InventoryRelayedEvent<TransformSpeakerVoiceEvent> args)
    {
        if (!component.Active)
            return;

        args.Args.VoiceId = component.VoiceId;
        // VG-Tweak Start
        args.Args.OverridesProfile = true;
        // VG-Tweak End
    }

    [SubscribeLocalEvent]
    private void OnSpeakerVoiceTransformImplant(EntityUid uid, VoiceMaskComponent component, ImplantRelayEvent<TransformSpeakerVoiceEvent> args)
    {
        if (!component.Active)
            return;

        args.Args.VoiceId = component.VoiceId;
        // VG-Tweak Start
        args.Args.OverridesProfile = true;
        // VG-Tweak End
    }
}
