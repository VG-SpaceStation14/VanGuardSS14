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
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Pulling.Events;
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
    public async Task CriticalEntersSoftcritAndBlocksActions()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(human), Is.True);
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.True);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(human).Standing, Is.False);
            Assert.That(_sBlocker.CanMove(human), Is.True);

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

        await Server.WaitPost(() => SEntMan.AddComponent<StunnedComponent>(human));
        await Server.WaitAssertion(() =>
            Assert.That(_sBlocker.CanMove(human), Is.False, "stun must still block softcrit movement"));
    }

    [Test]
    public async Task SoftcritCrawlsSlowerThanNormalCrawl()
    {
        var alive = await SpawnDummy();
        var aliveModifier = await WalkModifier(alive);

        var crawl = await SpawnDummy();
        await Server.WaitPost(() =>
            Assert.That(_sStun.TryKnockdown(crawl, TimeSpan.FromSeconds(30), autoStand: true), Is.True));
        var crawlModifier = await WalkModifier(crawl);

        var softcrit = await SpawnDummy();
        await Damage(softcrit, 200);
        var softcritModifier = await WalkModifier(softcrit);

        Assert.That(aliveModifier, Is.EqualTo(1f).Within(0.001f));
        Assert.That(crawlModifier, Is.LessThan(aliveModifier), "normal crawl must be slower than walking");
        Assert.That(softcritModifier, Is.LessThan(crawlModifier), "softcrit crawl must be slower than normal crawl");
    }

    [Test]
    public async Task SoftcritSpeechIsWhisperOnly()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);

        var spoken = await Say(human, "help");
        var whispered = await Whisper(human, "help");

        Assert.That(spoken, Has.Count.EqualTo(1));
        Assert.That(spoken[0].ObfuscatedMessage, Is.Not.Null, "say must become a whisper");
        Assert.That(whispered, Has.Count.EqualTo(1));
        Assert.That(whispered[0].ObfuscatedMessage, Is.Not.Null, "manual whisper must still work");
    }

    [Test]
    public async Task HardcritBlocksMovementActionsAndSpeech()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await EnterHardcrit(human);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(human), Is.True);
            Assert.That(_sBlocker.CanMove(human), Is.False);

            var move = new UpdateCanMoveEvent(human);
            SEntMan.EventBus.RaiseLocalEvent(human, move);
            Assert.That(move.Cancelled, Is.True);

            var use = new UseAttemptEvent(human, human);
            SEntMan.EventBus.RaiseLocalEvent(human, use);
            Assert.That(use.Cancelled, Is.True);

            var attack = new AttackAttemptEvent(human, null);
            SEntMan.EventBus.RaiseLocalEvent(human, attack);
            Assert.That(attack.Cancelled, Is.True);
        });

        Assert.That(await Say(human, "help"), Is.Empty);
        Assert.That(await Whisper(human, "help"), Is.Empty);
    }

    [Test]
    public async Task SoftcritMuteBlocksSpeechAndWhisper()
    {
        var human = await SpawnDummy();
        await Damage(human, 200);
        await Server.WaitPost(() =>
            Assert.That(_sStatus.TryAddStatusEffectDuration(human, "StatusEffectMuted", duration: null), Is.True));
        await Server.WaitRunTicks(1);

        Assert.That(await Say(human, "help"), Is.Empty);
        Assert.That(await Whisper(human, "help"), Is.Empty);
    }

    [Test]
    public async Task HardcritClosesAndReopensBodyAndOrganEyes()
    {
        var body = await SpawnDummy();
        await Damage(body, 200);
        await EnterHardcrit(body);

        await Server.WaitAssertion(() =>
        {
            var eyes = SEntMan.GetComponent<EyeBlinkingComponent>(body);
            Assert.That(eyes.Status.HasFlag(BlinkStatus.EyesClosed), Is.True, "body eyes must close");
        });

        var human = await SpawnProto("MobHuman");
        await Damage(human, 120);
        await EnterHardcrit(human);

        EntityUid eye = default;
        await Server.WaitAssertion(() =>
        {
            var bodyComp = SEntMan.GetComponent<BodyComponent>(human);
            Assert.That(bodyComp.Organs, Is.Not.Null);

            foreach (var organ in bodyComp.Organs!.ContainedEntities)
            {
                if (!SEntMan.TryGetComponent<EyeBlinkingComponent>(organ, out var eyes))
                    continue;

                eye = organ;
                Assert.That(eyes.Status.HasFlag(BlinkStatus.EyesClosed), Is.True, "organ eyes must close");
                break;
            }

            Assert.That(eye.IsValid(), Is.True, "MobHuman must have an eye organ");
        });

        await Damage(body, -200);
        await Damage(human, -120);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(body), Is.True);
            Assert.That(
                SEntMan.GetComponent<EyeBlinkingComponent>(body).Status.HasFlag(BlinkStatus.EyesClosed),
                Is.False,
                "body eyes must reopen");

            Assert.That(_sMobState.IsAlive(human), Is.True);
            Assert.That(
                SEntMan.GetComponent<EyeBlinkingComponent>(eye).Status.HasFlag(BlinkStatus.EyesClosed),
                Is.False,
                "organ eyes must reopen");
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
    public async Task RecoveryFromBothPhasesRestoresMovement()
    {
        var softcrit = await SpawnDummy();
        await Damage(softcrit, 200);
        await Server.WaitPost(() =>
            SEntMan.GetComponent<SoftcritComponent>(softcrit).HardcritAt = SGameTiming.CurTime);
        await Damage(softcrit, -200);

        var hardcrit = await SpawnDummy();
        await Damage(hardcrit, 200);
        await EnterHardcrit(hardcrit);
        await Damage(hardcrit, -200);

        await Server.WaitRunTicks(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(softcrit), Is.True, "softcrit: must recover");
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(softcrit), Is.False, "softcrit: phase must be cleared");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(softcrit), Is.False, "softcrit: knockdown must be cleared");
            Assert.That(SEntMan.HasComponent<CrawlerComponent>(softcrit), Is.True, "softcrit: crawler must be preserved");
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(softcrit).Standing, Is.True, "softcrit: must stand");
            Assert.That(_sBlocker.CanMove(softcrit), Is.True, "softcrit: must move");

            Assert.That(_sMobState.IsAlive(hardcrit), Is.True, "hardcrit: must recover");
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(hardcrit), Is.False, "hardcrit: phase must be cleared");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hardcrit), Is.False, "hardcrit: knockdown must be cleared");
            Assert.That(SEntMan.HasComponent<CrawlerComponent>(hardcrit), Is.True, "hardcrit: crawler must be preserved");
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(hardcrit).Standing, Is.True, "hardcrit: must stand");
            Assert.That(_sBlocker.CanMove(hardcrit), Is.True, "hardcrit: must move");
        });

        Assert.That(await WalkModifier(softcrit), Is.EqualTo(1f).Within(0.001f));
        Assert.That(await WalkModifier(hardcrit), Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public async Task HardcritTimerTransitionsAndSoftcritDoesNotAutoStand()
    {
        var softcrit = await SpawnDummy();
        await Damage(softcrit, 200);
        await Server.WaitRunTicks(120);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(softcrit), Is.True);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(softcrit).Standing, Is.False);
            Assert.That(_sBlocker.CanMove(softcrit), Is.True, "must remain conscious before the delay");
        });

        await Server.WaitPost(() => _sCfg.SetCVar(VGCCVars.MobStateSoftcritHardcritDelay, 0f));
        var hardcrit = await SpawnDummy();
        await Damage(hardcrit, 200);
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsCritical(hardcrit), Is.True);
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(hardcrit).Standing, Is.False);
            Assert.That(_sBlocker.CanMove(hardcrit), Is.False, "delay elapsed must enter hardcrit");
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
            Assert.That(SEntMan.GetComponent<KnockedDownComponent>(human).AutoStand, Is.False));

        await Damage(human, -200);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(human), Is.True);
            Assert.That(SEntMan.GetComponent<KnockedDownComponent>(human).AutoStand, Is.True);
        });
    }

    [Test]
    public async Task DeathFromBothPhasesClearsStateAndKeepsCorpseDown()
    {
        var softcrit = await SpawnDummy();
        await Damage(softcrit, 200);
        await Damage(softcrit, 400);

        var hardcrit = await SpawnDummy();
        await Damage(hardcrit, 200);
        await EnterHardcrit(hardcrit);
        await Damage(hardcrit, 400);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsDead(softcrit), Is.True, "softcrit: must die");
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(softcrit), Is.False, "softcrit: phase must be cleared");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(softcrit), Is.False, "softcrit: knockdown must be cleared");
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(softcrit).Standing, Is.False, "softcrit: corpse must lie");

            Assert.That(_sMobState.IsDead(hardcrit), Is.True, "hardcrit: must die");
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(hardcrit), Is.False, "hardcrit: phase must be cleared");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hardcrit), Is.False, "hardcrit: knockdown must be cleared");
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(hardcrit).Standing, Is.False, "hardcrit: corpse must lie");
        });
    }

    [Test]
    public async Task RejuvenateFromBothPhasesRestoresMovement()
    {
        var softcrit = await SpawnDummy();
        await Damage(softcrit, 200);

        var hardcrit = await SpawnDummy();
        await Damage(hardcrit, 200);
        await EnterHardcrit(hardcrit);

        await Server.WaitAssertion(() =>
            Assert.That(
                SEntMan.GetComponent<EyeBlinkingComponent>(hardcrit).Status.HasFlag(BlinkStatus.EyesClosed),
                Is.True,
                "hardcrit: eyes must be closed before rejuvenate"));

        await Server.WaitPost(() =>
        {
            _sRejuvenate.PerformRejuvenate(softcrit);
            _sRejuvenate.PerformRejuvenate(hardcrit);
        });
        await Server.WaitRunTicks(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sMobState.IsAlive(softcrit), Is.True, "softcrit: rejuvenate must revive");
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(softcrit), Is.False, "softcrit: phase must be cleared");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(softcrit), Is.False, "softcrit: knockdown must be cleared");
            Assert.That(_sBlocker.CanMove(softcrit), Is.True, "softcrit: must move");

            Assert.That(_sMobState.IsAlive(hardcrit), Is.True, "hardcrit: rejuvenate must revive");
            Assert.That(SEntMan.HasComponent<SoftcritComponent>(hardcrit), Is.False, "hardcrit: phase must be cleared");
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hardcrit), Is.False, "hardcrit: knockdown must be cleared");
            Assert.That(_sBlocker.CanMove(hardcrit), Is.True, "hardcrit: must move");
            Assert.That(
                SEntMan.GetComponent<EyeBlinkingComponent>(hardcrit).Status.HasFlag(BlinkStatus.EyesClosed),
                Is.False,
                "hardcrit: eyes must reopen");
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
}
