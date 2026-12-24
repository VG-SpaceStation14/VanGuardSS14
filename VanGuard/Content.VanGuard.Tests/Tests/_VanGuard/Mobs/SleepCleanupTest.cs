#nullable enable
using System;
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._VanGuard.Medicine;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Sound.Components;
using Content.Shared.Stunnable;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Mobs;

/// <summary>
///     Sleeping cleanup must not race the authoritative component state batch on the client.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class SleepCleanupTest : GameTest
{
    [SidedDependency(Side.Server)] private StatusEffectsSystem _status = default!;
    [SidedDependency(Side.Server)] private DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private IPrototypeManager _proto = default!;

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task ForcedSleepWakeCleansUpWithoutDuplicateClientDeletions()
    {
        EntityUid mob = default;
        NetEntity netMob = default;
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.DisableEnvironmentalDamage(mob);
            netMob = SEntMan.GetNetEntity(mob);
        });
        await RunTicksSync(2);

        await Server.WaitPost(() =>
        {
            Assert.That(_status.TryAddStatusEffectDuration(
                mob,
                SleepingSystem.StatusEffectForcedSleeping,
                TimeSpan.FromSeconds(1)), Is.True);
        });

        // Let the forced-sleep status expire while SleepingComponent remains on the mob.
        await RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SleepingComponent>(mob), Is.True,
                "the mob should still be asleep after the forced-sleep status ends");
            Assert.That(SEntMan.HasComponent<StunnedComponent>(mob), Is.True,
                "sleeping must keep the mob stunned until it wakes");
        });

        // Waking through damage removes SleepingComponent and its sleep-only components.
        await Server.WaitPost(() =>
        {
            var blunt = new ProtoId<DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(5));
            Assert.That(_damageable.TryChangeDamage(mob, damage), Is.True);
        });
        await RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SleepingComponent>(mob), Is.False,
                "damage should wake the mob");
            Assert.That(SEntMan.HasComponent<StunnedComponent>(mob), Is.False,
                "waking from forced sleep must clear the sleep stun");
            Assert.That(SEntMan.HasComponent<SpamEmitSoundComponent>(mob), Is.False,
                "waking from forced sleep must stop the sleep sound");
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(netMob, out var clientMob), Is.True);
            Assert.That(CEntMan.HasComponent<SleepingComponent>(clientMob!.Value), Is.False);
            Assert.That(CEntMan.HasComponent<StunnedComponent>(clientMob.Value), Is.False);
            Assert.That(CEntMan.HasComponent<SpamEmitSoundComponent>(clientMob.Value), Is.False);
        });
    }

    private sealed class SleepStateListenerSystem : EntitySystem
    {
        public readonly List<(EntityUid Uid, bool FellAsleep)> Events = new();

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<MetaDataComponent, SleepStateChangedEvent>(OnSleepStateChanged);
        }

        private void OnSleepStateChanged(Entity<MetaDataComponent> ent, ref SleepStateChangedEvent args)
        {
            Events.Add((ent.Owner, args.FellAsleep));
        }
    }

    [Test]
    public async Task DeletingSleepingMobSkipsWakeCleanup()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.DisableEnvironmentalDamage(mob);
            Assert.That(_status.TryAddStatusEffectDuration(
                mob,
                SleepingSystem.StatusEffectForcedSleeping,
                TimeSpan.FromSeconds(5)), Is.True);
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SleepingComponent>(mob), Is.True,
                "the mob should be asleep before deletion");
            Server.System<SleepStateListenerSystem>().Events.Clear();
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(mob));
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var events = Server.System<SleepStateListenerSystem>().Events;
            Assert.That(events.Exists(e => e.Uid == mob && !e.FellAsleep), Is.False,
                "terminating a sleeping mob must not run wake cleanup");
        });
    }

    [Test]
    public async Task StunStatusExpiryCleansUpWithoutDuplicateClientDeletions()
    {
        EntityUid mob = default;
        NetEntity netMob = default;
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.DisableEnvironmentalDamage(mob);
            netMob = SEntMan.GetNetEntity(mob);
        });
        await RunTicksSync(2);

        await Server.WaitPost(() =>
        {
            Assert.That(_status.TryAddStatusEffectDuration(
                mob,
                SharedStunSystem.StunId,
                TimeSpan.FromSeconds(1)), Is.True);
        });
        await RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<StunnedComponent>(mob), Is.False,
                "the stun status must be removed when it expires");
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(netMob, out var clientMob), Is.True);
            Assert.That(CEntMan.HasComponent<StunnedComponent>(clientMob!.Value), Is.False);
        });
    }
}
