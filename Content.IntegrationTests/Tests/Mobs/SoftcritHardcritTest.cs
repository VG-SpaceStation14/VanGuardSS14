#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.Softcrit;
using Content.Shared.ActionBlocker;
using Content.Shared.CCVar;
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
    [SidedDependency(Side.Server)] private IConfigurationManager _sCfg = default!;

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
}
