#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._VanGuard.Softcrit;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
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

    private EntityUid SpawnCritDummy() => SSpawn(CritDummy);

    private void DoDamage(EntityUid uid, FixedPoint2 amount)
    {
        _sDamageable.TryChangeDamage(uid, new DamageSpecifier(SProtoMan.Index(TestDamageGroup), amount));
    }

    private bool Has<T>(EntityUid uid) where T : IComponent
        => SEntMan.HasComponent<T>(uid);

    /// <summary>
    ///     Forces the immediate softcrit → hardcrit promotion on the next
    ///     <see cref="SharedSoftcritHardcritSystem.Update"/> tick.
    /// </summary>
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

        var con = new ConsciousAttemptEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, ref con);
        Assert.That(con.Cancelled, Is.False);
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

        // With default 0.25 multiplier softcrit walking is intentionally slower
        // than ordinary crawling.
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

        var con = new ConsciousAttemptEvent(human);
        SEntMan.EventBus.RaiseLocalEvent(human, ref con);
        Assert.That(con.Cancelled, Is.True);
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
        // KnockedDownComponent is preserved so the corpse stays lying down.
        Assert.That(Has<KnockedDownComponent>(human), Is.True);
        var standing = SEntMan.GetComponent<StandingStateComponent>(human);
        Assert.That(standing.Standing, Is.False);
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

        // More damage keeps the mob in hardcrit until death.
        DoDamage(human, 50);
        Assert.That(_sMobState.IsCritical(human), Is.True);
        Assert.That(Has<HardcritComponent>(human), Is.True);
        Assert.That(Has<SoftcritComponent>(human), Is.False);
    }
}
