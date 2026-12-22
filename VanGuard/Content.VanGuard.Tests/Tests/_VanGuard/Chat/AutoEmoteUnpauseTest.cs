#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.Chat;
using Content.Server.Chat.Systems;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._VanGuard.Chat;

/// <summary>
///     Regression coverage for the VanGuardTweak in <c>AutoEmoteSystem.OnUnpaused</c>.
///     <see cref="AutoEmoteComponent.NextEmoteTime"/> is a <see cref="TimeSpan.MaxValue"/>
///     sentinel for "no emotes scheduled" (the default initial value, and the value set
///     by <c>RemoveEmote</c> when the last emote is dropped without removing the component).
///     Adding <see cref="EntityUnpausedEvent.PausedTime"/> to <see cref="TimeSpan.MaxValue"/>
///     overflows, which used to surface from <c>MapRenderer</c> when an entity holding an
///     empty AutoEmoteComponent was paused and then unpaused by the renderer's cleanup.
/// </summary>
[TestFixture]
public sealed class AutoEmoteUnpauseTest : GameTest
{
    /// <summary>
    ///     Real prototype shipped by Resources/Prototypes/Voice/auto_emotes.yml so the
    ///     test exercises the same code path the production game does, rather than
    ///     poking the component's internal timer dictionaries directly (the
    ///     [Access] attribute forbids external writes).
    /// </summary>
    private static readonly ProtoId<AutoEmotePrototype> ActiveEmoteId = "ZombieGroan";

    [Test]
    public async Task UnpausedWithEmptyTimersDoesNotOverflow()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            // Mimic the failure scenario from MapRenderer: an entity with an
            // AutoEmoteComponent that has no active emotes (EmoteTimers empty,
            // NextEmoteTime == TimeSpan.MaxValue sentinel).
            var ent = SEntMan.SpawnEntity(null, map.GridCoords);
            var autoEmote = SEntMan.AddComponent<AutoEmoteComponent>(ent);

            Assert.That(autoEmote.EmoteTimers, Is.Empty,
                "Freshly added components have no scheduled emotes");
            Assert.That(autoEmote.NextEmoteTime, Is.EqualTo(TimeSpan.MaxValue),
                "Freshly added components carry the TimeSpan.MaxValue sentinel");

            // Drive the unpause with a non-zero duration. The upstream code
            // would throw OverflowException here; the VanGuardTweak must
            // short-circuit before touching the sentinel.
            var ev = new EntityUnpausedEvent(TimeSpan.FromSeconds(5));
            Assert.DoesNotThrow(() => SEntMan.EventBus.RaiseLocalEvent(ent, ref ev),
                "Unpausing a component in its sentinel state must not overflow");

            // The component should be unchanged: still empty, still in the
            // sentinel state, so the next Update() tick is a no-op for it.
            Assert.That(autoEmote.EmoteTimers, Is.Empty);
            Assert.That(autoEmote.NextEmoteTime, Is.EqualTo(TimeSpan.MaxValue),
                "The sentinel value must be preserved, not replaced with an overflowed timestamp");
        });
    }

    [Test]
    public async Task UnpausedWithActiveTimersStillShiftsThem()
    {
        // Guard against the tweak accidentally swallowing the normal path:
        // components with real timers must still compensate for the paused
        // duration, otherwise emotes would fire earlier than intended after
        // an unpause. The fix is restricted to the TimeSpan.MaxValue sentinel,
        // so we go through AutoEmoteSystem.AddEmote with a real prototype to
        // populate the timers legitimately.
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ent = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<AutoEmoteComponent>(ent);

            var sys = SEntMan.System<AutoEmoteSystem>();
            Assert.That(sys.AddEmote(ent, ActiveEmoteId), Is.True,
                "The real AutoEmotePrototype used by the test must be loaded");

            // Confirm we left the sentinel state: AddEmote must have set a real timer.
            var autoEmote = SEntMan.GetComponent<AutoEmoteComponent>(ent);
            Assert.That(autoEmote.EmoteTimers, Has.Count.EqualTo(1));
            Assert.That(autoEmote.NextEmoteTime, Is.Not.EqualTo(TimeSpan.MaxValue));

            var before = autoEmote.NextEmoteTime;
            var beforeEmote = autoEmote.EmoteTimers[ActiveEmoteId];
            var pausedFor = TimeSpan.FromSeconds(7);
            var ev = new EntityUnpausedEvent(pausedFor);
            Assert.DoesNotThrow(() => SEntMan.EventBus.RaiseLocalEvent(ent, ref ev),
                "Raising an unpause event for a populated AutoEmoteComponent must not throw");

            Assert.That(autoEmote.NextEmoteTime, Is.EqualTo(before + pausedFor),
                "Active timers must still be shifted by PausedTime");
            Assert.That(autoEmote.EmoteTimers[ActiveEmoteId], Is.EqualTo(beforeEmote + pausedFor),
                "Per-emote timers must still be shifted by PausedTime");
        });
    }
}
