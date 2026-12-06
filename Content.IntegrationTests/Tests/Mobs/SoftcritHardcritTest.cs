#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Chat.Systems;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.Softcrit;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Systems;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.ForceSay;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinking;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Pulling.Events;
using Content.Shared.Speech;
using Content.Shared.Speech.Muting;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Mobs;

[TestOf(typeof(SharedSoftcritHardcritSystem))]
public sealed class SoftcritHardcritTest : GameTest
{
    private const string CritDummy = "SoftcritHardcritTestDummy";

    private static readonly ProtoId<DamageGroupPrototype> TestDamageGroup = "Brute";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  name: {CritDummy}
  id: {CritDummy}
  components:
  - type: Damageable
  - type: MobState
  - type: MobThresholds
    thresholds:
      0: Alive
      200: Critical
      400: Dead
  - type: MobStateActions
  - type: StandingState
  - type: Crawler
  - type: InputMover
  - type: MovementSpeedModifier
";

    [SidedDependency(Side.Server)] private MobStateSystem _sMobState = null!;
    [SidedDependency(Side.Server)] private DamageableSystem _sDamageable = null!;
    [SidedDependency(Side.Server)] private ActionBlockerSystem _sBlocker = null!;
    [SidedDependency(Side.Server)] private SharedSoftcritHardcritSystem _sSoftcrit = null!;
    [SidedDependency(Side.Server)] private SharedStunSystem _sStun = default!;
    [SidedDependency(Side.Server)] private IConfigurationManager _sCfg = null!;
    [SidedDependency(Side.Server)] private RejuvenateSystem _sRejuvenate = null!;
    [SidedDependency(Side.Server)] private ChatSystem _sChat = null!;
    [SidedDependency(Side.Server)] private MovementSpeedModifierSystem _sMoveMod = null!;

    // Inline listener system. TestListenerSystem<TEvent> only subscribes
    // to directed events (via SubscribeLocalEvent<TestListenerComponent,
    // TEvent>), but EntitySpokeEvent is raised broadcast from
    // ChatSystem.SendEntityWhisper. We need a custom listener that
    // subscribes via SubscribeAllEvent so we can observe it.
    private sealed class WhisperListenerSystem : EntitySystem
    {
        public List<EntitySpokeEvent> Events = new();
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

    private EntityUid SpawnCritDummy() => SSpawn(CritDummy);

    private void DoDamage(EntityUid uid, FixedPoint2 amount)
    {
        _sDamageable.TryChangeDamage(uid, new DamageSpecifier(SProtoMan.Index(TestDamageGroup), amount));
    }

    private bool Has<T>(EntityUid uid) where T : IComponent
        => SEntMan.HasComponent<T>(uid);

    private void ForceHardcritTick(EntityUid uid)
    {
        Assert.That(_sSoftcrit.ForceHardcritTick(uid), Is.True);
        Server.RunTicks(1);
    }
    [Test]
    [RunOnSide(Side.Server)]
    public void AliveToCritEntersSoftcritImmediately()
    {
        var human = SpawnCritDummy();
        Assert.That(_sMobState.IsAlive(human), Is.True);
        DoDamage(human, 200);
        Assert.That(_sMobState.IsCritical(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        Assert.That(Has<KnockedDownComponent>(human), Is.True);
        Assert.That(Has<CrawlerComponent>(human), Is.True);
        var standing = SEntMan.GetComponent<StandingStateComponent>(human);
        Assert.That(standing.Standing, Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritAllowsMovementButBlocksActions()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        var move = new UpdateCanMoveEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, move);
        Assert.That(move.Cancelled, Is.False);
        var useEv = new UseAttemptEvent(human, human);
        SEntMan.EventBus.RaiseLocalEvent(human, useEv);
        Assert.That(useEv.Cancelled, Is.True);
        var attackEv = new AttackAttemptEvent(human, null);
        SEntMan.EventBus.RaiseLocalEvent(human, attackEv);
        Assert.That(attackEv.Cancelled, Is.True);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritKeepsConsciousness()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sBlocker.CanConsciouslyPerformAction(human), Is.False,
            "ActionBlockerSystem must keep denying conscious actions in softcrit.");
        Assert.That(_sSoftcrit.IsConscious(human), Is.True,
            "Softcrit mob must be reported as conscious by IsConscious().");
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritCrawlIsSlowerThanAliveCrawl()
    {
        var baseline = SpawnCritDummy();
        DoDamage(baseline, 0);
        var ev1 = new RefreshMovementSpeedModifiersEvent();
        SEntMan.EventBus.RaiseLocalEvent(baseline, ev1);
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        var ev2 = new RefreshMovementSpeedModifiersEvent();
        SEntMan.EventBus.RaiseLocalEvent(human, ev2);
        Assert.That(ev2.WalkSpeedModifier, Is.LessThan(ev1.WalkSpeedModifier));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritBlocksMovementAndConsciousness()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        ForceHardcritTick(human);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        var move = new UpdateCanMoveEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, move);
        Assert.That(move.Cancelled, Is.True);
        Assert.That(_sBlocker.CanConsciouslyPerformAction(human), Is.False);
        Assert.That(_sSoftcrit.IsConscious(human), Is.False);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritToAliveRestoresStandingAndMovement()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        DoDamage(human, -200);
        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        Assert.That(Has<KnockedDownComponent>(human), Is.False);
        Assert.That(Has<CrawlerComponent>(human), Is.False);
        var standing = SEntMan.GetComponent<StandingStateComponent>(human);
        Assert.That(standing.Standing, Is.True);
        Assert.That(_sSoftcrit.IsConscious(human), Is.True);
        var move = new UpdateCanMoveEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, move);
        Assert.That(move.Cancelled, Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void CriticalToDeadPreservesKnockedDown()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        DoDamage(human, 400);
        Assert.That(_sMobState.IsDead(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        Assert.That(Has<KnockedDownComponent>(human), Is.True);
        var standing = SEntMan.GetComponent<StandingStateComponent>(human);
        Assert.That(standing.Standing, Is.False);
        Assert.That(_sSoftcrit.IsConscious(human), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritMovementStillBlockedByActionBlocker()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        Assert.That(_sBlocker.CanMove(human), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritSurvivesFurtherDamageUntilDeath()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        DoDamage(human, 50);
        Assert.That(_sMobState.IsCritical(human), Is.True);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task SoftcritSuppressesAutoStandupFromPreviousKnockdown()
    {
        var human = SpawnCritDummy();
        _sStun.TryKnockdown(human, TimeSpan.FromSeconds(1), autoStand: true);
        var knocked = SEntMan.GetComponent<KnockedDownComponent>(human);
        Assert.That(knocked.AutoStand, Is.True);
        Assert.That(knocked.NextUpdate > SGameTiming.CurTime);
        DoDamage(human, 200);
        Assert.That(_sMobState.IsCritical(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        var knocked2 = SEntMan.GetComponent<KnockedDownComponent>(human);
        Assert.That(knocked2.AutoStand, Is.False);
        await Server.WaitRunTicks(120);
        var standing = SEntMan.GetComponent<StandingStateComponent>(human);
        Assert.That(standing.Standing, Is.False);
        Assert.That(_sMobState.IsCritical(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        DoDamage(human, -200);
        await Server.WaitRunTicks(5);
        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<KnockedDownComponent>(human), Is.False);
        Assert.That(Has<CrawlerComponent>(human), Is.False);
        standing = SEntMan.GetComponent<StandingStateComponent>(human);
        Assert.That(standing.Standing, Is.True);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritRespectsDefaultDelay()
    {
        var delay = _sCfg.GetCVar(VGCCVars.MobStateSoftcritHardcritDelay);
        Assert.That(delay, Is.GreaterThan(0f));
        Assert.That(delay, Is.EqualTo(10f));
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        var soft = SEntMan.GetComponent<SoftcritComponent>(human);
        Assert.That(soft.HardcritAt, Is.GreaterThan(SGameTiming.CurTime));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritPromotesToHardcritAfterDelay()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        ForceHardcritTick(human);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        Assert.That(_sMobState.IsCritical(human), Is.True);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritDelayZeroSkipsToHardcritImmediately()
    {
        _sCfg.SetCVar(VGCCVars.MobStateSoftcritHardcritDelay, 0f);
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Server.RunTicks(1);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task RecoveryBeforeDelayStaysAlive()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        DoDamage(human, -200);
        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        await Server.WaitRunTicks(800);
        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        Assert.That(_sSoftcrit.IsConscious(human), Is.True);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task DeathBeforeDelayClearsPhases()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        DoDamage(human, 400);
        Assert.That(_sMobState.IsDead(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        await Server.WaitRunTicks(800);
        Assert.That(_sMobState.IsDead(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<HardcritComponent>(human), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritPlusStunStillBlocksMovement()
    {
        var human = SpawnCritDummy();
        _sStun.TryAddStunDuration(human, TimeSpan.FromSeconds(5));
        DoDamage(human, 200);
        Assert.That(Has<StunnedComponent>(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        Assert.That(_sBlocker.CanMove(human), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritDisallowsPulling()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        var pullEv = new StartPullAttemptEvent(human, human);
        SEntMan.EventBus.RaiseLocalEvent(human, pullEv);
        Assert.That(pullEv.Cancelled, Is.True);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritRejectsSpeechWithoutDeathgaspBypass()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        var speakEv = new SpeakAttemptEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, speakEv);
        Assert.That(speakEv.Cancelled, Is.True);
        SEntMan.AddComponent<AllowNextCritSpeechComponent>(human);
        var bypassEv = new SpeakAttemptEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, bypassEv);
        Assert.That(bypassEv.Cancelled, Is.False);
        Assert.That(Has<AllowNextCritSpeechComponent>(human), Is.False);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritAllowsWhisper()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);
        var whisperEv = new WhisperAttemptEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, whisperEv);
        Assert.That(whisperEv.Cancelled, Is.False,
            "Softcrit mob must be allowed to whisper.");
        var speakEv = new SpeakAttemptEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, speakEv);
        Assert.That(speakEv.Cancelled, Is.True,
            "Normal speech must still be blocked for softcrit mobs.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritBlocksWhisper()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);
        var whisperEv = new WhisperAttemptEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, whisperEv);
        Assert.That(whisperEv.Cancelled, Is.True,
            "Hardcrit mob must not be allowed to whisper.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritCrawlMultiplierDefaultIsHalfOfNormalCrawl()
    {
        var mult = _sCfg.GetCVar(VGCCVars.MobStateSoftcritCrawlMultiplier);
        Assert.That(mult, Is.EqualTo(0.5f),
            "Play testing found 0.25 to feel too slow. The default should be half of normal crawl speed.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritMovementRestoresOnHeal()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);
        Assert.That(_sBlocker.CanMove(human), Is.False);

        DoDamage(human, -200);
        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(_sBlocker.CanMove(human), Is.True,
            "After healing out of hardcrit the mob must be able to move.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void RepeatedCritHealCyclesRestoreMovement()
    {
        for (var i = 0; i < 3; i++)
        {
            var human = SpawnCritDummy();
            DoDamage(human, 200);
            ForceHardcritTick(human);
            Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);
            DoDamage(human, -200);
            Assert.That(_sMobState.IsAlive(human), Is.True);
            Assert.That(_sBlocker.CanMove(human), Is.True,
                $"Cycle {i}: mob must walk after heal.");
            Assert.That(Has<KnockedDownComponent>(human), Is.False);
            Assert.That(Has<CrawlerComponent>(human), Is.False);
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritClosesEyes()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);
        var eyes = SEntMan.GetComponent<EyeBlinkingComponent>(human);
        Assert.That((eyes.Status & BlinkStatus.EyesClosed) != BlinkStatus.Normal,
            "Hardcrit mob must have its eyes closed.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritEyesReopenOnHeal()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        var beforeEyes = SEntMan.GetComponent<EyeBlinkingComponent>(human);
        Assert.That((beforeEyes.Status & BlinkStatus.EyesClosed) != BlinkStatus.Normal);
        DoDamage(human, -200);
        Assert.That(_sMobState.IsAlive(human), Is.True);
        var afterEyes = SEntMan.GetComponent<EyeBlinkingComponent>(human);
        Assert.That((afterEyes.Status & BlinkStatus.EyesClosed) == BlinkStatus.Normal,
            "Eyes must reopen when the mob recovers from hardcrit.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritWhisperReachesEntitySpokeEvent()
    {
        // Verifies the REAL chat path: TrySendInGameICMessage with
        // InGameICChatType.Whisper -> SendEntityWhisper -> our VG-Tweak
        // WhisperAttemptEvent -> EntitySpokeEvent. This catches the
        // regression where ActionBlocker.CanSpeak (which cancels
        // SpeakAttemptEvent for the entire Critical state) would run
        // BEFORE WhisperAttemptEvent, silently dropping softcrit whispers.
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "psst", InGameICChatType.Whisper, ChatTransmitRange.Normal);

        var fromThisMob = listener.Events.Where(e => e.Source == human).ToList();
        Assert.That(fromThisMob, Is.Not.Empty,
            "Softcrit whisper must reach EntitySpokeEvent through the real chat path.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritWhisperDoesNotReachEntitySpokeEvent()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "psst", InGameICChatType.Whisper, ChatTransmitRange.Normal);

        var fromThisMob = listener.Events.Where(e => e.Source == human).ToList();
        Assert.That(fromThisMob, Is.Empty,
            "Hardcrit whisper must not reach EntitySpokeEvent.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void AliveWhisperAndSpeakBothWork()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        Assert.That(_sMobState.IsAlive(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "hi", InGameICChatType.Whisper, ChatTransmitRange.Normal);
        _sChat.TrySendInGameICMessage(human, "hi", InGameICChatType.Speak, ChatTransmitRange.Normal);

        var fromThisMob = listener.Events.Where(e => e.Source == human).ToList();
        Assert.That(fromThisMob.Count, Is.EqualTo(2),
            "Alive mob must produce EntitySpokeEvent for both whisper and speak.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task RejuvenateDuringSoftcritRestoresMovement()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);

        _sRejuvenate.PerformRejuvenate(human);
        await Server.WaitRunTicks(5);

        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
        Assert.That(Has<KnockedDownComponent>(human), Is.False);
        Assert.That(Has<CrawlerComponent>(human), Is.False);
        Assert.That(_sBlocker.CanMove(human), Is.True,
            "Rejuvenate from softcrit must restore movement.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task RejuvenateDuringHardcritRestoresMovement()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);

        _sRejuvenate.PerformRejuvenate(human);
        await Server.WaitRunTicks(5);

        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(Has<HardcritComponent>(human), Is.False);
        Assert.That(Has<KnockedDownComponent>(human), Is.False);
        Assert.That(Has<CrawlerComponent>(human), Is.False);
        Assert.That(_sBlocker.CanMove(human), Is.True,
            "Rejuvenate from hardcrit must restore movement.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task NoDeferredRegressionAfterSoftcritHeal()
    {
        // Catches the bug where the OnHardcritCanMove gate fires on the
        // Critical -> Alive transition frame because HardcritComponent
        // is still present (RemCompDeferred runs after UpdateCanMove).
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        DoDamage(human, -200);
        Assert.That(_sMobState.IsAlive(human), Is.True);

        // Wait several ticks to make sure no deferred event handler
        // flips InputMoverComponent.CanMove back to false later.
        for (var i = 0; i < 5; i++)
            await Server.WaitRunTicks(1);

        Assert.That(_sBlocker.CanMove(human), Is.True,
            "Movement must remain restored across multiple ticks after heal.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task SoftcritAppliedCrawlMultiplierIsCrawlerTimesSoftcritMultiplier()
    {
        // Verifies the actual applied speed modifier, not just the
        // CVar default. SS13 BandaStation uses additive_slowdown=2 for
        // softcrit on top of additive_slowdown=4 for crawling. VanGuard
        // uses CrawlerComponent.SpeedModifier=0.4 (the default) and the
        // softcrit multiplier, so the expected combined value is
        // 0.4 * MobStateSoftcritCrawlMultiplier (= 0.4 * 0.5 = 0.2).
        const float CrawlerDefaultModifier = 0.4f;
        var expected = CrawlerDefaultModifier * _sCfg.GetCVar(VGCCVars.MobStateSoftcritCrawlMultiplier);
        Assert.That(expected, Is.EqualTo(0.2f).Within(0.001f));

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(Has<SoftcritComponent>(human), Is.True);
        Assert.That(Has<CrawlerComponent>(human), Is.True);

        _sMoveMod.RefreshMovementSpeedModifiers(human);
        await Server.WaitRunTicks(1);
        var mod = SEntMan.GetComponent<MovementSpeedModifierComponent>(human);
        Assert.That(mod.WalkSpeedModifier, Is.EqualTo(expected).Within(0.001f),
            $"Softcrit walk modifier must be {expected} (0.4 crawler * 0.5 softcrit).");
        Assert.That(mod.SprintSpeedModifier, Is.EqualTo(expected).Within(0.001f),
            $"Softcrit sprint modifier must be {expected} (0.4 crawler * 0.5 softcrit).");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task AliveCrawlModifierUnchangedBySoftcritCVar()
    {
        // Verifies the MobStateSoftcritCrawlMultiplier does not leak
        // into normal crawl: an alive mob without SoftcritComponent must
        // not have the softcrit penalty applied even when CrawlerComponent
        // is present.
        var expected = 1f;

        var human = SpawnCritDummy();
        Assert.That(_sMobState.IsAlive(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);

        _sMoveMod.RefreshMovementSpeedModifiers(human);
        await Server.WaitRunTicks(1);
        var mod = SEntMan.GetComponent<MovementSpeedModifierComponent>(human);
        Assert.That(mod.WalkSpeedModifier, Is.EqualTo(expected).Within(0.001f),
            "Alive mob without SoftcritComponent must have walk modifier 1.0.");
    }

    // Helper for the auto-whisper tests below. EntitySpokeEvent carries
    // ObfuscatedMessage set for whisper and null for speak; the receiving
    // listener can therefore distinguish the two paths without inspecting
    // any private ChatSystem state.
    private EntitySpokeEvent? SpokeFrom(EntityUid src, List<EntitySpokeEvent> events)
        => events.LastOrDefault(e => e.Source == src);

    [Test]
    [RunOnSide(Side.Server)]
    public void AliveSpeakGoesThroughSpeakPath()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        Assert.That(_sMobState.IsAlive(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "hello", InGameICChatType.Speak, ChatTransmitRange.Normal);

        var ev = SpokeFrom(human, listener.Events);
        Assert.That(ev, Is.Not.Null, "Alive Speak must reach EntitySpokeEvent.");
        Assert.That(ev!.ObfuscatedMessage, Is.Null,
            "Alive Speak must NOT carry an ObfuscatedMessage (that field is whisper-only).");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void AliveWhisperGoesThroughWhisperPath()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        Assert.That(_sMobState.IsAlive(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "psst", InGameICChatType.Whisper, ChatTransmitRange.Normal);

        var ev = SpokeFrom(human, listener.Events);
        Assert.That(ev, Is.Not.Null, "Alive Whisper must reach EntitySpokeEvent.");
        Assert.That(ev!.ObfuscatedMessage, Is.Not.Null,
            "Alive Whisper must carry an ObfuscatedMessage.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritSpeakAutoConvertsToWhisper()
    {
        // Core of this change: a conscious softcrit mob who picks the
        // "say" chat channel on the client must have their message routed
        // through SendEntityWhisper, not silently dropped.
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "hello", InGameICChatType.Speak, ChatTransmitRange.Normal);

        var ev = SpokeFrom(human, listener.Events);
        Assert.That(ev, Is.Not.Null,
            "Softcrit Speak must reach EntitySpokeEvent via the auto-whisper path.");
        Assert.That(ev!.ObfuscatedMessage, Is.Not.Null,
            "Softcrit Speak must produce an ObfuscatedMessage, like a normal whisper.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritWhisperStillWorks()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "psst", InGameICChatType.Whisper, ChatTransmitRange.Normal);

        var ev = SpokeFrom(human, listener.Events);
        Assert.That(ev, Is.Not.Null, "Softcrit Whisper must still reach EntitySpokeEvent.");
        Assert.That(ev!.ObfuscatedMessage, Is.Not.Null,
            "Softcrit Whisper must still produce an ObfuscatedMessage.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritWhisperNotDoubleConverted()
    {
        // Make sure the auto-conversion does not run twice on the
        // already-whisper path: only one EntitySpokeEvent must fire.
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "psst", InGameICChatType.Whisper, ChatTransmitRange.Normal);

        var ev = SpokeFrom(human, listener.Events);
        Assert.That(ev, Is.Not.Null);
        Assert.That(listener.Events.Count(e => e.Source == human), Is.EqualTo(1),
            "Softcrit Whisper must produce exactly one EntitySpokeEvent (no double conversion).");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritSpeakBlocked()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "hello", InGameICChatType.Speak, ChatTransmitRange.Normal);

        Assert.That(listener.Events.Any(e => e.Source == human), Is.False,
            "Hardcrit Speak must NOT reach EntitySpokeEvent.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void HardcritWhisperBlocked()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(_sSoftcrit.IsInHardcrit(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "psst", InGameICChatType.Whisper, ChatTransmitRange.Normal);

        Assert.That(listener.Events.Any(e => e.Source == human), Is.False,
            "Hardcrit Whisper must NOT reach EntitySpokeEvent.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void SoftcritMutedSpeakStillBlocked()
    {
        // The auto-conversion must NOT bypass MutedStatusEffectComponent:
        // SendEntityWhisper skips ActionBlocker.CanSpeak for softcrit
        // mobs, so a muted softcrit mob typing "say hello" must still
        // be rejected through the upstream Speak path (which will be
        // blocked by MutedStatusEffectSystem's SpeakAttemptEvent hook).
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True);
        SEntMan.AddComponent<MutedStatusEffectComponent>(human);

        _sChat.TrySendInGameICMessage(human, "hello", InGameICChatType.Speak, ChatTransmitRange.Normal);

        Assert.That(listener.Events.Any(e => e.Source == human), Is.False,
            "Softcrit + Muted Speak must NOT auto-convert to a working whisper.");
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void DeadSpeakPathUnchanged()
    {
        // Sanity check that the auto-conversion does not affect the
        // upstream Dead path. Dead mobs cannot speak in upstream SS14;
        // this test must continue to pass exactly as it did before
        // the auto-whisper change.
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        DoDamage(human, 400);
        Assert.That(_sMobState.IsDead(human), Is.True);

        _sChat.TrySendInGameICMessage(human, "hello", InGameICChatType.Speak, ChatTransmitRange.Normal);

        Assert.That(listener.Events.Any(e => e.Source == human), Is.False,
            "Dead Speak must continue to be blocked (upstream behaviour).");
    }
}
