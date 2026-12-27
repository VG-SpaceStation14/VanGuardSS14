using System.Linq;
using System.Threading.Tasks;
// VG-Tweak Start: voice profiles
using Content.Corvax.Interfaces.Shared;
// VG-Tweak End
using Content.Server.Communications;
using Content.Server.Power.Components;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Station.Systems;
using Content.Shared.Chat;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Corvax.TTS;
using Content.Shared.GameTicking;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Station.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Content.Shared.Speech.Muting;
using Content.Shared.Ghost.Components;
// VG-Tweak Start: voice profiles
using Content.Server._VanGuard.VoiceProfiles;
using Content.Shared._VanGuard.VoiceProfiles;
// VG-Tweak End

namespace Content.Server.Corvax.TTS;

// ReSharper disable once InconsistentNaming
public sealed partial class TTSSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private TTSManager _ttsManager = default!;
    [Dependency] private StationSystem _stationSystem = default!;
    [Dependency] private IRobustRandom _rng = default!;
    // VG-Tweak Start
    [Dependency] private ISharedSponsorsManager _sponsors = default!;
    [Dependency] private VoiceProfileSystem _voiceProfiles = default!;
    // VG-Tweak End

    private readonly HashSet<string> _sampleText = new()
    {
        // Neutral / Declarative
        "Съешь же ещё этих мягких французских булок, да выпей чаю.",
        "Инженеры закончили настройку сингулярности, теперь всё работает стабильно.",
        "Квартирмейстер подтвердил заказ на новую партию оборудования.",

        // Interrogative / Questions (rising intonation at the end)
        "Капитан, вы уверены что хотите назначить клоуна на должность главы персонала?",
        "Вы слышали эти странные крики в техах? Мне кажется туда ходить небезопасно.",
        "Вы не видели Гамлета? Мне кажется он забегал к вам на кухню.",
        "Здесь есть доктор? Человек умирает от отравленного пончика! Нужна помощь!",
        "Бармен, налей мне самого крепкого вина, которое есть в твоих запасах?",

        // Exclamatory / Emotional (emphasis on UPPERCASE words)
        "Эс Бэ! Тут человек в сером костюме, с тулбоксом и в маске! ПОМОГИТЕ!!",
        "Учёные, тут странная аномалия в баре! Она уже съела МИМА!",
        "Возле эвакуационного шаттла РАЗГЕРМЕТИЗАЦИЯ! Инженеры, нам СРОЧНО нужна ваша помощь!",
        "Капитан, КЛОУН разбрасывает банановые кожурки под ноги офицерам!",

        // Mixed / Question + Exclamation
        "Ты серьёзно думаешь, что это хорошая идея?!",
        "Что ты делаешь?! Немедленно прекрати!",
        "Ты это видел?! Это было невероятно!",

        // Ellipsis / Pauses for Suspense
        "Я думаю... нам стоит пересмотреть этот план...",
        "Странно... я только что видел здесь кого-то... но никого нет...",
        "Командир... я должен вам кое-что сказать... это важно...",

        // Strong Emphasis (НЕТ / ДА / НЕ)
        "НЕТ! Я НЕ пойду в этот отсек! Это СЛИШКОМ опасно!",
        "ДА! Мы сделали это! ПОБЕДА!",
        "Я ТРЕБУЮ! Немедленно прекратить эксперименты!",

        // Short Radio / Command Style
        "Внимание всем! Переходим на аварийный режим работы!",
        "Приём! Требуется подкрепление в зоне мостика!",

        // Long Sentences / Breath Pauses
        "Я хочу чтобы вы знали, что эта станция лучшая во всём секторе, и каждый из вас вносит огромный вклад в наше общее дело, поэтому я горжусь вами.",

        // Lists / Enumeration
        "Что нам нужно сделать? Во-первых, проверить системы; во-вторых, подготовить отчёт; и в-третьих, доложить командованию.",
        "В ящике лежат: инструмент, медицинские наборы и противогазы.",

        // Calm / Reassuring
        "Не волнуйтесь, я контролирую ситуацию, всё будет хорошо.",
        "Сохраняйте спокойствие, мы уже на подходе к решению.",
        // Да я подписал все на английском и чо? Вчіть мову
    };

    // VG-Tweak Start
    private static readonly ProtoId<TTSVoicePrototype> AnnouncementSpeaker = "Baya";
    // VG-Tweak End

    // VG-Tweak Start: stable default used as a fallback for profile lookups
    private static readonly ProtoId<TTSVoicePrototype> DefaultVoice = "Aidar";
    // VG-Tweak End
    // private static readonly ProtoId<TTSVoicePrototype> AnnouncementSpeaker = "Glados"; // VG-Tweak

    private const int MaxMessageChars = 100 * 2; // same as SingleBubbleCharLimit * 2
    private const float AnnouncementDelay = 2.25f;
    private const float TTSRange = SharedChatSystem.VoiceRange * 1.5f;
    private bool _isEnabled;

    public override void Initialize()
    {
        _cfg.OnValueChanged(CCCVars.TTSEnabled, v => _isEnabled = v, true);

        RegisterRateLimits();
    }

    [SubscribeLocalEvent]
    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
        => _ttsManager.ResetCache();

    [SubscribeNetworkEvent]
    private async void OnRequestPreviewTTS(RequestPreviewTTSEvent ev, EntitySessionEventArgs args)
    {
        if (!_isEnabled)
            return;

        // VG-Tweak Start: preview supports immutable profile ids as well as the
        // legacy prototype list.  SponsorOnly prototype previews now check the
        // server-side sponsor tier instead of trusting the client.
        var isProfile = VoiceProfileIds.IsProfile(ev.VoiceId);
        string fallbackSpeaker;
        if (isProfile)
        {
            fallbackSpeaker = "Aidar";
        }
        else
        {
            if (!ProtoMan.TryIndex<TTSVoicePrototype>(ev.VoiceId, out var protoVoice))
                return;

            if (protoVoice.SponsorOnly
                && !VoiceProfilePolicy.CanUseSponsorOnlyVoice(_sponsors.GetServerTier(args.SenderSession.UserId)))
            {
                return;
            }

            fallbackSpeaker = protoVoice.Speaker;
        }
        // VG-Tweak End

        if (HandleRateLimit(args.SenderSession) != RateLimitStatus.Allowed)
            return;

        var previewText = _rng.Pick(_sampleText);
        // VG-Tweak Start
        var soundData = await GenerateTTS(
            previewText,
            fallbackSpeaker,
            voiceProfileId: isProfile ? ev.VoiceId : null);
        // VG-Tweak End
        if (soundData is null)
            return;

        RaiseNetworkEvent(
            new PlayTTSEvent(soundData),
            Filter.SinglePlayer(args.SenderSession),
            recordReplay: false);
    }

    [SubscribeLocalEvent]
    private void OnConsoleAnnouncement(ref CommunicationConsoleAnnouncementEvent ev)
    {
        if (!_isEnabled || string.IsNullOrEmpty(ev.Text))
            return;

        var station = _stationSystem.GetOwningStation(ev.Sender);
        if (station == null)
            return;

        if (!HasComp<StationDataComponent>(station))
            return;

        TTSVoicePrototype? voicePrototype = null;

        // VG-Tweak Start
        string effect = "";
        string? voiceProfileId = null;
        // VG-Tweak End

        if (TryComp<TTSComponent>(ev.Sender, out var ttsComp) && !HasComp<MutedStatusEffectComponent>(ev.Sender))
        {
            if (!string.IsNullOrEmpty(ttsComp.VoicePrototypeId))
            {
                ProtoMan.TryIndex(ttsComp.VoicePrototypeId, out voicePrototype);
            }
            // VG-Tweak Start
            effect = ttsComp.Effect;
            voiceProfileId = ttsComp.VoiceProfileId;
            // VG-Tweak End
        }

        if (voicePrototype == null)
        {
            if (!ProtoMan.TryIndex(AnnouncementSpeaker, out voicePrototype))
                return;
        }

        // VG-Tweak Start
        HandleConsoleAnnouncement(ev.Text, voicePrototype.Speaker, ev.Component.Sound, station.Value, effect, voiceProfileId);
        // VG-Tweak End
        // HandleConsoleAnnouncement(ev.Text, voicePrototype.Speaker, ev.Component.Sound, station.Value); // VG-Tweak
    }

    // VG-Tweak Start
    private async void HandleConsoleAnnouncement(
        string text,
        string speaker,
        SoundSpecifier sound,
        EntityUid station,
        string effect = "",
        string? voiceProfileId = null)
    // VG-Tweak End
    // private async void HandleConsoleAnnouncement(
    //     string text,
    //     string speaker,
    //     SoundSpecifier sound,
    //     EntityUid station) // VG-Tweak
    {
        var textSanitized = Sanitize(text);
        if (string.IsNullOrEmpty(textSanitized))
            return;

        if (char.IsLetter(textSanitized[^1]))
            textSanitized += ".";

        var ssmlTraits = SoundTraits.RateFast | SoundTraits.PitchMedium;
        var textSsml = ToSsmlText(textSanitized, ssmlTraits);

        // VG-Tweak Start: SS14 resolves the recipe; TTS is stateless
        var voiceRecipe = await ResolveVoiceRecipeAsync(voiceProfileId);
        if (voiceRecipe == null)
            voiceProfileId = null;
        var soundData = await _ttsManager.ConvertTextToSpeech(speaker, textSsml, effect, voiceProfileId, voiceRecipe);
        // VG-Tweak End
        // var soundData = await _ttsManager.ConvertTextToSpeech(speaker, textSsml); // VG-Tweak

        if (soundData is null)
            return;

        var timeDelay = (float)_audio.GetAudioLength(_audio.ResolveSound(sound)).TotalSeconds + AnnouncementDelay;

        Timer.Spawn(TimeSpan.FromSeconds(timeDelay),
            () =>
        {
            var filter = GetStationFilter(station);
            if (filter == null)
                return;

            RaiseNetworkEvent(new PlayTTSEvent(soundData),
                filter,
                recordReplay: false);
        });
    }

    private Filter? GetStationFilter(Entity<StationDataComponent?> station)
    {
        return !Resolve(station, ref station.Comp, false) ? null : _stationSystem.GetInStation(station.Comp);
    }

    [SubscribeLocalEvent(before: [typeof(RadioSystem), typeof(HeadsetSystem)])]  // Before the channel is cleared
    private void OnEntitySpoke(Entity<TTSComponent> ent, ref EntitySpokeEvent args)
    {
        if (!_isEnabled || args.Message.Length > MaxMessageChars)
            return;

        // VG-Tweak Start: a selected immutable profile is independent of the
        // legacy fallback prototype.  Masks and other overrides suppress it.
        var legacyVoiceId = ent.Comp.VoicePrototypeId?.Id;
        var voiceProfileId = ent.Comp.VoiceProfileId;
        if (string.IsNullOrEmpty(legacyVoiceId) && string.IsNullOrEmpty(voiceProfileId))
            return;

        var voiceEv = new TransformSpeakerVoiceEvent(ent, legacyVoiceId ?? string.Empty);
        RaiseLocalEvent(ent, voiceEv);
        var voiceId = voiceEv.VoiceId;

        if (voiceEv.OverridesProfile)
        {
            voiceProfileId = null;
        }
        else if (voiceProfileId != null
                 && ent.Comp.VoiceProfileFallbackId is { } fallback
                 && !string.IsNullOrEmpty(voiceId)
                 && voiceId != fallback.Id)
        {
            // Another system changed VoicePrototypeId after spawn.  Treat that
            // as an override instead of letting the profile silently win.
            voiceProfileId = null;
        }
        // VG-Tweak End

        // VG-Tweak Start: safe fallback speaker for profile voices
        if (!ProtoMan.TryIndex<TTSVoicePrototype>(voiceId, out var protoVoice))
        {
            if (voiceProfileId == null || !ProtoMan.TryIndex<TTSVoicePrototype>(DefaultVoice, out protoVoice))
                return;
        }
        // VG-Tweak End

        if (args.ObfuscatedMessage != null)
        {
            HandleWhisper(ent, args.Message, protoVoice.Speaker, args.Channel, voiceProfileId);
            return;
        }

        HandleSay(ent, args.Message, protoVoice.Speaker, args.Channel, voiceProfileId);
    }

    private async void HandleSay(
        EntityUid uid,
        string message,
        string speaker,
        RadioChannelPrototype? channel,
        // VG-Tweak Start: optional immutable voice profile
        string? voiceProfileId = null)
        // VG-Tweak End
    {
        // VG-Tweak Start
        string effect = "";
        if (TryComp<TTSComponent>(uid, out var ttsComp))
            effect = ttsComp.Effect;

        var soundData = await GenerateTTS(message, speaker, false, effect, voiceProfileId);
        // VG-Tweak End
        // var soundData = await GenerateTTS(message, speaker); // VG-Tweak

        if (soundData is null)
            return;

        // Should be here because EntitySpokeEvent may be called on the entities in the PVS range, but not always in range where player receives chat messages
        var filter = GetReceiversFilter(uid, TTSRange);
        if (filter.Recipients.Any())
        {
            RaiseNetworkEvent(new PlayTTSEvent(soundData, GetNetEntity(uid)), filter, recordReplay: false);
        }

        if (channel != null)
        {
            // VG-Tweak Start
            string radioEffect = "Radio";
            if (!string.IsNullOrEmpty(effect))
                radioEffect = $"{effect},{radioEffect}";

            var radioSoundData = await GenerateTTS(message, speaker, false, radioEffect, voiceProfileId);
            if (radioSoundData != null)
                SendTTSToRadio(radioSoundData, uid, channel, false);
            // VG-Tweak End
            // SendTTSToRadio(soundData, uid, channel, false); // VG-Tweak
        }
    }

    private async void HandleWhisper(
        EntityUid uid,
        string message,
        string speaker,
        RadioChannelPrototype? channel,
        // VG-Tweak Start: optional immutable voice profile
        string? voiceProfileId = null)
        // VG-Tweak End
    {
        // VG-Tweak Start
        string effect = "";
        if (TryComp<TTSComponent>(uid, out var ttsComp))
            effect = ttsComp.Effect;

        var fullSoundData = await GenerateTTS(message, speaker, true, effect, voiceProfileId);
        // VG-Tweak End
        // var fullSoundData = await GenerateTTS(message, speaker, true); // VG-Tweak

        if (fullSoundData is null)
            return;

        var fullTtsEvent = new PlayTTSEvent(fullSoundData, GetNetEntity(uid), true);

        // TODO: Check obstacles
        var filter = GetReceiversFilter(uid, SharedChatSystem.WhisperClearRange);
        if (filter.Recipients.Any())
        {
            RaiseNetworkEvent(fullTtsEvent, filter, recordReplay: false);
        }

        if (channel != null)
        {
            // VG-Tweak Start
            string radioEffect = "Radio";
            if (!string.IsNullOrEmpty(effect))
                radioEffect = $"{effect},{radioEffect}";

            var radioSoundData = await GenerateTTS(message, speaker, true, radioEffect, voiceProfileId);
            if (radioSoundData != null)
                SendTTSToRadio(radioSoundData, uid, channel);
            // VG-Tweak End
            // SendTTSToRadio(fullSoundData, uid, channel); // VG-Tweak
        }
    }

    private void SendTTSToRadio(byte[] soundData, EntityUid sourceUid, RadioChannelPrototype channel, bool isWhisper = true)
    {
        var channelFlag = GetChannelFlag(channel.ID);
        if (channelFlag == RadioChannelFlag.None)
            return; // Unknown - Skip

        if (!CanTransmitFrom(sourceUid, channel))
            return;

        var netSource = GetNetEntity(sourceUid);
        var ttsEvent = new PlayTTSEvent(soundData, netSource, isWhisper, true);
        var filter = Filter.Empty();

        var sourceMapId = Transform(sourceUid).MapID;
        var hasActiveServer = HasActiveServer(sourceMapId, channel.ID);

        var query = EntityQueryEnumerator<ActiveRadioComponent, TransformComponent>();
        while (query.MoveNext(out var receiver, out var radio, out var transform))
        {
            if (!radio.ReceiveAllChannels && !radio.Channels.Contains(channel.ID))
                continue;

            if (!channel.LongRange && transform.MapID != sourceMapId && !radio.GlobalReceive)
                continue;

            var needServer = !channel.LongRange && !HasComp<TelecomExemptComponent>(receiver);
            if (needServer && !hasActiveServer)
                continue;

            var attemptEv = new RadioReceiveAttemptEvent(channel, sourceUid, receiver);
            RaiseLocalEvent(ref attemptEv);
            RaiseLocalEvent(receiver, ref attemptEv);
            if (attemptEv.Cancelled)
                continue;

            EntityUid? wearer = null;

            // Receiver could be, for example, a Borg
            if (TryComp(receiver, out ActorComponent? actor)
                && !HasComp<GhostComponent>(receiver)) // Save the ghosts ears
            {
                wearer = receiver;
            }
            // Wearer is the entity currently wearing the headset
            else if (TryComp<HeadsetComponent>(receiver, out var headset))
            {
                if (!headset.Enabled || !headset.IsEquipped)
                    continue;

                wearer = transform.ParentUid;
            }

            if (wearer == null)
                continue;

            if (!TryComp(wearer.Value, out actor))
                continue;

            var session = actor.PlayerSession;
            if (session.AttachedEntity == sourceUid)
                continue;

            var playerFilter = _netCfg.GetClientCVar(session.Channel, CCCVars.TTSRadioFilter);
            var playerFlag = (RadioChannelFlag)playerFilter;
            if (!playerFlag.HasFlag(channelFlag))
                continue;

            filter.AddPlayer(session);
        }

        if (!filter.Recipients.Any())
            return;

        RaiseNetworkEvent(ttsEvent, filter, recordReplay: false);
    }

    private bool CanTransmitFrom(EntityUid uid, RadioChannelPrototype channel)
    {
        if (TryComp<IntrinsicRadioTransmitterComponent>(uid, out var transmitter))
            return transmitter.Channels.Contains(channel.ID);

        if (TryComp<WearingHeadsetComponent>(uid, out var wearing)
            && TryComp<EncryptionKeyHolderComponent>(wearing.Headset, out var encryption))
        {
            return encryption.Channels.Contains(channel.ID);
        }

        return false;
    }

    /// <inheritdoc cref="TelecomServerComponent"/>
    private bool HasActiveServer(MapId mapId, string channelId)
    {
        var servers = EntityQuery<TelecomServerComponent, EncryptionKeyHolderComponent, ApcPowerReceiverComponent, TransformComponent>();
        foreach (var (_, keys, power, transform) in servers)
        {
            if (transform.MapID == mapId && power.Powered
                && keys.Channels.Contains(channelId))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Maps channel prototype ID to RadioChannelFlag.
    /// </summary>
    private static RadioChannelFlag GetChannelFlag(string channelId)
    {
        return channelId switch
        {
            "Common" => RadioChannelFlag.Common,
            "Command" => RadioChannelFlag.Command,
            "Engineering" => RadioChannelFlag.Engineering,
            "Medical" => RadioChannelFlag.Medical,
            "Science" => RadioChannelFlag.Science,
            "Security" => RadioChannelFlag.Security,
            "Service" => RadioChannelFlag.Service,
            "Supply" => RadioChannelFlag.Supply,
            "Legal" => RadioChannelFlag.Legal,
            "Syndicate" => RadioChannelFlag.Syndicate,
            "Binary" => RadioChannelFlag.Binary,
            "Handheld" => RadioChannelFlag.Handheld,
            "Freelance" => RadioChannelFlag.Freelance,
            "CentCom" => RadioChannelFlag.CentCom,
            "Xenoborg" => RadioChannelFlag.Xenoborg,
            "Mothership" => RadioChannelFlag.Mothership,
            _ => RadioChannelFlag.None,
        };
    }

    // TODO: Check obstacles
    private Filter GetReceiversFilter(EntityUid sourceUid, float range)
    {
        var pvs = Filter.Pvs(sourceUid);
        var filter = Filter.Empty();

        foreach (var player in pvs.Recipients)
        {
            if (player.AttachedEntity is not { Valid: true } playerEntity)
                continue;

            var transformEntity = Transform(playerEntity);

            if (transformEntity.MapID != Transform(sourceUid).MapID)
                continue;

            if (!Transform(sourceUid).Coordinates.TryDistance(EntityManager, transformEntity.Coordinates, out var distance)
                || distance >= range)
                continue;

            filter.AddPlayer(player);
        }

        return filter;
    }

    // VG-Tweak Start: SS14 resolves recipes from its main database
    private async Task<VoiceProfileRecipeData?> ResolveVoiceRecipeAsync(string? voiceProfileId)
    {
        if (string.IsNullOrWhiteSpace(voiceProfileId))
            return null;
        return await _voiceProfiles.GetRecipeAsync(voiceProfileId);
    }
    // VG-Tweak End

    // ReSharper disable once InconsistentNaming
    // VG-Tweak Start
    private async Task<byte[]?> GenerateTTS(
        string text,
        string speaker,
        bool isWhisper = false,
        string effect = "",
        string? voiceProfileId = null)
    // VG-Tweak End
    // private async Task<byte[]?> GenerateTTS(string text, string speaker, bool isWhisper = false) // VG-Tweak
    {
        var textSanitized = Sanitize(text);

        if (string.IsNullOrEmpty(textSanitized))
            return null;

        if (char.IsLetter(textSanitized[^1]))
            textSanitized += ".";

        SoundTraits ssmlTraits;
        if (isWhisper)
        {
            ssmlTraits = SoundTraits.RateSlow | SoundTraits.PitchVerylow | SoundTraits.VolumeXSoft;
        }
        else
        {
            ssmlTraits = SoundTraits.RateFast | SoundTraits.PitchMedium;
        }

        var textSsml = ToSsmlText(textSanitized, ssmlTraits);
        // VG-Tweak Start: SS14 resolves the recipe; TTS is stateless
        var voiceRecipe = await ResolveVoiceRecipeAsync(voiceProfileId);
        if (voiceRecipe == null)
            voiceProfileId = null;
        return await _ttsManager.ConvertTextToSpeech(speaker, textSsml, effect, voiceProfileId, voiceRecipe);
        // VG-Tweak End
        // return await _ttsManager.ConvertTextToSpeech(speaker, textSsml); // VG-Tweak
    }
}
