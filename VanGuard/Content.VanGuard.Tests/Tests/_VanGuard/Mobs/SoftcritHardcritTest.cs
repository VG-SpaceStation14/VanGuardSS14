#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Chat.Systems;
using Content.Server._VanGuard.Softcrit;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.Softcrit;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Systems;
using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinking;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Pulling.Events;
using Content.Shared.Speech;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._VanGuard.Mobs;

[TestFixture]
[TestOf(typeof(SoftcritHardcritSystem))]
public sealed class SoftcritHardcritTest : GameTest
{
    private const string CritDummy = "VgSoftcritHardcritTestDummy";

    private static readonly ProtoId<DamageGroupPrototype> TestDamageGroup = "Brute";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  name: VgSoftcritHardcritTestDummy
  id: VgSoftcritHardcritTestDummy
  components:
  - type: Damageable
  - type: Injurable
  - type: MobState
  - type: MobThresholds
    thresholds:
      0: Alive
      200: Critical
      400: Dead
  - type: MobStateActions
  - type: StandingState
  - type: Crawler
  - type: Physics
    bodyType: KinematicController
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.35
        density: 50
        mask:
        - MobMask
        layer:
        - MobLayer
  - type: InputMover
  - type: MovementSpeedModifier
  - type: EyeBlinking
  - type: Speech
  - type: StatusEffectContainer
";

    [SidedDependency(Side.Server)] private MobStateSystem _sMobState = null!;
    [SidedDependency(Side.Server)] private DamageableSystem _sDamageable = null!;
    [SidedDependency(Side.Server)] private ActionBlockerSystem _sBlocker = null!;
    [SidedDependency(Side.Server)] private SharedStunSystem _sStun = null!;
    [SidedDependency(Side.Server)] private EyeBlinkingSystem _sEyeBlinking = null!;
    [SidedDependency(Side.Server)] private IConfigurationManager _sCfg = null!;
    [SidedDependency(Side.Server)] private RejuvenateSystem _sRejuvenate = null!;
    [SidedDependency(Side.Server)] private ChatSystem _sChat = null!;
    [SidedDependency(Side.Server)] private MovementSpeedModifierSystem _sMoveMod = null!;
    [SidedDependency(Side.Server)] private StatusEffectsSystem _sStatus = null!;

    private sealed partial class SpeechListenerSystem : EntitySystem
    {
        public readonly List<EntitySpokeEvent> Events = new();

        public override void Initialize()
        {
            base.Initialize();
            SubscribeAllEvent<EntitySpokeEvent>(OnSpoke);
        }

        private void OnSpoke(EntitySpokeEvent ev)
        {
            Events.Add(ev);
        }
    }

    private async Task<EntityUid> SpawnDummy()
    {
        return await SpawnProto(CritDummy);
    }

    private async Task<EntityUid> SpawnProto(string prototype)
    {
        EntityUid uid = default;
        await Server.WaitPost(() => uid = SSpawn(prototype));
        return uid;
    }

    private async Task Damage(EntityUid uid, FixedPoint2 amount)
    {
        await Server.WaitPost(() =>
            _sDamageable.TryChangeDamage(uid, new DamageSpecifier(SProtoMan.Index(TestDamageGroup), amount)));
    }

    private async Task EnterHardcrit(EntityUid uid)
    {
        await Server.WaitPost(() =>
            SEntMan.GetComponent<SoftcritComponent>(uid).HardcritAt = SGameTiming.CurTime);
        await Server.WaitRunTicks(1);
    }

    private async Task<bool> CanMove(EntityUid uid)
    {
        var canMove = false;
        await Server.WaitAssertion(() => canMove = _sBlocker.CanMove(uid));
        return canMove;
    }

    private async Task<float> WalkModifier(EntityUid uid)
    {
        var modifier = 0f;
        await Server.WaitAssertion(() =>
        {
            _sMoveMod.RefreshMovementSpeedModifiers(uid);
            modifier = SEntMan.GetComponent<MovementSpeedModifierComponent>(uid).WalkSpeedModifier;
        });
        return modifier;
    }

    private async Task<List<EntitySpokeEvent>> CaptureSpeech(EntityUid source, Action send)
    {
        var events = new List<EntitySpokeEvent>();

        await Server.WaitPost(() =>
        {
            var listener = SEntMan.System<SpeechListenerSystem>();
            listener.Events.Clear();

            send();

            events.AddRange(listener.Events.Where(ev => ev.Source == source));
        });

        return events;
    }

    private Task<List<EntitySpokeEvent>> Say(EntityUid source, string message)
    {
        return CaptureSpeech(source,
            () => _sChat.TrySendInGameICMessage(source, message, InGameICChatType.Speak, ChatTransmitRange.Normal));
    }

    private Task<List<EntitySpokeEvent>> Whisper(EntityUid source, string message)
    {
        return CaptureSpeech(source,
            () => _sChat.TrySendInGameICMessage(source, message, InGameICChatType.Whisper, ChatTransmitRange.Normal));
    }

    [Test]
    public async Task CriticalEntersSoftcritAndCanCrawl()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<SoftcritComponent>(human).Hardcrit, Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.False);
            Assert.That(_sBlocker.CanMove(human), Is.True);
        });
    }

    [Test]
    public async Task SoftcritBlocksActionsButNotMovement()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);

        await Server.WaitAssertion(() =>
        {
            var move = new UpdateCanMoveEvent(human);
            SEntMan.EventBus.RaiseLocalEvent(human, move);
            Assert.That(move.Cancelled, Is.False);

            var use = new UseAttemptEvent(human, human);
            SEntMan.EventBus.RaiseLocalEvent(human, use);
            Assert.That(use.Cancelled, Is.True);

            var attack = new AttackAttemptEvent(human, null);
            SEntMan.EventBus.RaiseLocalEvent(human, attack);
            Assert.That(attack.Cancelled, Is.True);

            var pull = new StartPullAttemptEvent(human, human);
            SEntMan.EventBus.RaiseLocalEvent(human, pull);
            Assert.That(pull.Cancelled, Is.True);
        });
    }

    [Test]
    public async Task SoftcritCrawlSpeedIsSlowerThanNormalCrawl()
    {
        var human = await SpawnDummy();
        var aliveModifier = await WalkModifier(human);
        Assert.That(aliveModifier, Is.EqualTo(1f).Within(0.001f));

        await Damage(human, 200);

        var expected = 0f;
        await Server.WaitAssertion(() =>
        {
            var crawler = SEntMan.GetComponent<CrawlerComponent>(human);
            expected = crawler.SpeedModifier * _sCfg.GetCVar(VGCCVars.MobStateSoftcritCrawlMultiplier);
        });

        var softcritModifier = await WalkModifier(human);
        Assert.That(softcritModifier, Is.EqualTo(expected).Within(0.001f));
        Assert.That(softcritModifier, Is.LessThan(aliveModifier));
    }

    [Test]
    public async Task SoftcritSpeakIsWhispered()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);

        var events = await Say(human, "help");
        Assert.That(events, Has.Count.EqualTo(1));
        Assert.That(events[0].ObfuscatedMessage, Is.Not.Null);
    }

    [Test]
    public async Task SoftcritWhisperWorks()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);

        var events = await Whisper(human, "help");
        Assert.That(events, Has.Count.EqualTo(1));
        Assert.That(events[0].ObfuscatedMessage, Is.Not.Null);
    }

    [Test]
    public async Task HardcritBlocksSpeechAndWhisper()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await EnterHardcrit(human);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(human), Is.True);
            Assert.That(SEntMan.TryGetComponent<SoftcritComponent>(human, out var softcrit), Is.True);
            Assert.That(softcrit!.Hardcrit, Is.True);

            var speak = new SpeakAttemptEvent(human);
            SEntMan.EventBus.RaiseLocalEvent(human, speak);
            Assert.That(speak.Cancelled, Is.True);

            Assert.That(_sBlocker.CanMove(human), Is.False);
        });

        Assert.That(await Say(human, "help"), Is.Empty);
        Assert.That(await Whisper(human, "help"), Is.Empty);
    }

    [Test]
    public async Task SoftcritMuteStillBlocksSpeechAndWhisper()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Server.WaitPost(() =>
            Assert.That(_sStatus.TryAddStatusEffectDuration(human, "StatusEffectMuted", duration: null), Is.True));
        await Server.WaitRunTicks(1);

        Assert.That(await Say(human, "help"), Is.Empty);
        Assert.That(await Whisper(human, "help"), Is.Empty);

        await Server.WaitAssertion(() =>
        {
            var speak = new SpeakAttemptEvent(human);
            SEntMan.EventBus.RaiseLocalEvent(human, speak);
            Assert.That(speak.Cancelled, Is.True);
        });
    }

    [Test]
    public async Task HardcritClosesEyesAndRecoveryOpensThem()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await EnterHardcrit(human);

        await Server.WaitAssertion(() =>
        {
            var eyes = SEntMan.GetComponent<EyeBlinkingComponent>(human);
            Assert.That(eyes.Status.HasFlag(BlinkStatus.EyesClosed), Is.True);
        });

        await Damage(human, -200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(human), Is.True);
            var eyes = SEntMan.GetComponent<EyeBlinkingComponent>(human);
            Assert.That(eyes.Status.HasFlag(BlinkStatus.EyesClosed), Is.False);
        });
    }

    [Test]
    public async Task HardcritClosesOrganMountedEyes()
    {
        var human = await SpawnProto("MobHuman");
        await Damage(human, 120);
        await EnterHardcrit(human);

        EntityUid eye = default;
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.GetComponent<BodyComponent>(human);
            Assert.That(body.Organs, Is.Not.Null);

            foreach (var organ in body.Organs!.ContainedEntities)
            {
                if (!SEntMan.TryGetComponent<EyeBlinkingComponent>(organ, out var eyes))
                    continue;

                eye = organ;
                Assert.That(eyes.Status.HasFlag(BlinkStatus.EyesClosed), Is.True);
                break;
            }

            Assert.That(eye.IsValid(), Is.True);
        });

        await Damage(human, -120);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(human), Is.True);
            var eyes = SEntMan.GetComponent<EyeBlinkingComponent>(eye);
            Assert.That(eyes.Status.HasFlag(BlinkStatus.EyesClosed), Is.False);
        });
    }

    [Test]
    public async Task RecoveryDoesNotOpenEyesClosedByThePlayer()
    {
        var human = await SpawnDummy();
        await Server.WaitPost(() => _sEyeBlinking.SetEyesClosed(human, true));
        await Damage(human, 200);
        await EnterHardcrit(human);
        await Damage(human, -200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(human), Is.True);
            var eyes = SEntMan.GetComponent<EyeBlinkingComponent>(human);
            Assert.That(eyes.Status.HasFlag(BlinkStatus.EyesClosed), Is.True);
        });
    }

    [Test]
    public async Task SoftcritRecoveryRestoresMovementAndKeepsCrawler()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Damage(human, -200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<CrawlerComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.True);
            Assert.That(_sBlocker.CanMove(human), Is.True);
        });

        Assert.That(await WalkModifier(human), Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public async Task HardcritRecoveryRestoresMovement()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await EnterHardcrit(human);
        await Damage(human, -200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.False);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.True);
            Assert.That(_sBlocker.CanMove(human), Is.True);
        });

        Assert.That(await WalkModifier(human), Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public async Task SoftcritDoesNotAutoStand()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Server.WaitRunTicks(120);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<SoftcritComponent>(human).Hardcrit, Is.False);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.False);
        });
    }

    [Test]
    public async Task SoftcritKeepsPreExistingKnockdownAndRestoresAutoStand()
    {
        var human = await SpawnDummy();
        await Server.WaitPost(() =>
            Assert.That(_sStun.TryKnockdown(human, TimeSpan.FromSeconds(5), autoStand: true), Is.True));
        await Damage(human, 200);

        await Server.WaitAssertion(() =>
        {
            var knocked = SEntMan.GetComponent<KnockedDownComponent>(human);
            Assert.That(knocked.AutoStand, Is.False);
        });

        await Damage(human, -200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<KnockedDownComponent>(human).AutoStand, Is.True);
        });
    }

    [Test]
    public async Task SoftcritDelayZeroEntersHardcritOnNextTick()
    {
        await Server.WaitPost(() => _sCfg.SetCVar(VGCCVars.MobStateSoftcritHardcritDelay, 0f));
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(human), Is.True);
            Assert.That(SEntMan.TryGetComponent<SoftcritComponent>(human, out var softcrit), Is.True);
            Assert.That(softcrit!.Hardcrit, Is.True);
            Assert.That(_sBlocker.CanMove(human), Is.False);
        });
    }

    [Test]
    public async Task DeathFromSoftcritKeepsCorpseDownAndClearsPhase()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Damage(human, 400);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsDead(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.False);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.False);
        });
    }

    [Test]
    public async Task DeathFromHardcritKeepsCorpseDownAndClearsPhase()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await EnterHardcrit(human);
        await Damage(human, 400);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsDead(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.False);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.False);
        });
    }

    [Test]
    public async Task RejuvenateFromSoftcritRestoresMovement()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Server.WaitPost(() => _sRejuvenate.PerformRejuvenate(human));
        await Server.WaitRunTicks(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.False);
            Assert.That(_sBlocker.CanMove(human), Is.True);
        });
    }

    [Test]
    public async Task RejuvenateFromHardcritRestoresMovement()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await EnterHardcrit(human);
        await Server.WaitPost(() => _sRejuvenate.PerformRejuvenate(human));
        await Server.WaitRunTicks(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.False);
            Assert.That(_sBlocker.CanMove(human), Is.True);
        });
    }

    [Test]
    public async Task RepeatedCritCyclesLeaveNoResidualState()
    {
        var human = await SpawnDummy();

        for (var i = 0; i < 3; i++)
        {
            await Damage(human, 200);
            await EnterHardcrit(human);
            await Damage(human, -200);

            await Server.WaitAssertion(() =>
            {
                Assert.That(_sMobState.IsAlive(human), Is.True, $"cycle {i}");
                Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False, $"cycle {i}");
                Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.False, $"cycle {i}");
                Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.True, $"cycle {i}");
                Assert.That(_sBlocker.CanMove(human), Is.True, $"cycle {i}");
            });
        }
    }

    [Test]
    public async Task StunStillBlocksSoftcritMovement()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Server.WaitPost(() => SEntMan.AddComponent<StunnedComponent>(human));

        Assert.That(await CanMove(human), Is.False);
    }
}
