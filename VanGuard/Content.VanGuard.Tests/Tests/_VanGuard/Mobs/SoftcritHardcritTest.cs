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

namespace Content.IntegrationTests.Tests._VanGuard.Mobs;

/// <summary>
///     VanGuard softcrit / hardcrit phase split. Tests live in the
///     <c>Content.VanGuard.Tests</c> project because they exercise our
///     own production systems (<c>Content.Shared._VanGuard.Softcrit</c>)
///     and the upstream <c>MobStateSystem.Subscribers.cs</c> / chat
///     VG-Tweak blocks. Per the project rules, VanGuard tests must not
///     live in <c>Content.IntegrationTests</c>, which is upstream code.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedSoftcritHardcritSystem))]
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

    // Listener for broadcast EntitySpokeEvent. TestListenerSystem<TEvent>
    // subscribes to directed events, but EntitySpokeEvent is raised
    // broadcast from ChatSystem.SendEntityWhisper, so we need a custom
    // system that subscribes via SubscribeAllEvent.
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

    [SidedDependency(Side.Server)] private MobStateSystem _sMobState = null!;
    [SidedDependency(Side.Server)] private DamageableSystem _sDamageable = null!;
    [SidedDependency(Side.Server)] private ActionBlockerSystem _sBlocker = null!;
    [SidedDependency(Side.Server)] private SharedSoftcritHardcritSystem _sSoftcrit = null!;
    [SidedDependency(Side.Server)] private SharedStunSystem _sStun = default!;
    [SidedDependency(Side.Server)] private IConfigurationManager _sCfg = null!;
    [SidedDependency(Side.Server)] private RejuvenateSystem _sRejuvenate = null!;
    [SidedDependency(Side.Server)] private ChatSystem _sChat = null!;
    [SidedDependency(Side.Server)] private MovementSpeedModifierSystem _sMoveMod = null!;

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

    #region Phase entry / exit

    [Test]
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
    public void HardcritMovementStillBlockedByActionBlocker()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        Assert.That(_sBlocker.CanMove(human), Is.False);
    }

    [Test]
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

    #endregion

    #region Delay configuration

    [Test]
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

    #endregion

    #region Restriction regressions

    [Test]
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
    public void SoftcritDisallowsPulling()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        var pullEv = new StartPullAttemptEvent(human, human);
        SEntMan.EventBus.RaiseLocalEvent(human, pullEv);
        Assert.That(pullEv.Cancelled, Is.True);
    }

    [Test]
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
    public void SoftcritCrawlMultiplierDefaultIsHalfOfNormalCrawl()
    {
        var mult = _sCfg.GetCVar(VGCCVars.MobStateSoftcritCrawlMultiplier);
        Assert.That(mult, Is.EqualTo(0.5f),
            "Play testing found 0.25 to feel too slow. The default should be half of normal crawl speed.");
    }

    [Test]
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
                "Cycle " + i + ": mob must walk after heal.");
            Assert.That(Has<KnockedDownComponent>(human), Is.False);
            Assert.That(Has<CrawlerComponent>(human), Is.False);
        }
    }

    [Test]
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

    #endregion

    #region Chat path

    // Helper for the auto-whisper tests below. EntitySpokeEvent carries
    // ObfuscatedMessage set for whisper and null for speak; the receiving
    // listener can therefore distinguish the two paths without inspecting
    // any private ChatSystem state.
    private EntitySpokeEvent? SpokeFrom(EntityUid src, List<EntitySpokeEvent> events)
        => events.LastOrDefault(e => e.Source == src);

    [Test]
    public void SoftcritWhisperReachesEntitySpokeEvent()
    {
        var listener = SEntMan.System<WhisperListenerSystem>();
        listener.Events.Clear();

        var human = SpawnCritDummy();
        DoDamage(human, 200);
        Assert.That(_sSoftcrit.IsInSoftcrit(human), Is.True,
            "Softcrit mob must be entered into softcrit after DoDamage(human, 200).");

        _sChat.TrySendInGameICMessage(human, "psst", InGameICChatType.Whisper, ChatTransmitRange.Normal);

        var fromThisMob = listener.Events.Where(e => e.Source == human).ToList();
        Assert.That(fromThisMob, Is.Not.Empty,
            "Softcrit whisper must reach EntitySpokeEvent through the real chat path.");
    }

    [Test]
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
    public async Task NoDeferredRegressionAfterSoftcritHeal()
    {
        var human = SpawnCritDummy();
        DoDamage(human, 200);
        ForceHardcritTick(human);
        DoDamage(human, -200);
        Assert.That(_sMobState.IsAlive(human), Is.True);

        for (var i = 0; i < 5; i++)
            await Server.WaitRunTicks(1);

        Assert.That(_sBlocker.CanMove(human), Is.True,
            "Movement must remain restored across multiple ticks after heal.");
    }

    [Test]
    public async Task SoftcritAppliedCrawlMultiplierIsCrawlerTimesSoftcritMultiplier()
    {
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
            "Softcrit walk modifier must be " + expected + " (0.4 crawler * 0.5 softcrit).");
        Assert.That(mod.SprintSpeedModifier, Is.EqualTo(expected).Within(0.001f),
            "Softcrit sprint modifier must be " + expected + " (0.4 crawler * 0.5 softcrit).");
    }

    [Test]
    public async Task AliveCrawlModifierUnchangedBySoftcritCVar()
    {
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

    [Test]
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
    public void SoftcritSpeakAutoConvertsToWhisper()
    {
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
    public void SoftcritWhisperNotDoubleConverted()
    {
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
    public void SoftcritMutedSpeakStillBlocked()
    {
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
    public void DeadSpeakPathUnchanged()
    {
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

    #endregion
}
