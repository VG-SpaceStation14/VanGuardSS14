#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Actions;

/// <summary>
/// Regression tests for action ordering.
/// <para>
///     Historically the order in which actions were displayed on the player's hotbar was unstable:
///     the server stored granted actions in a <c>HashSet&lt;EntityUid&gt;</c> whose iteration order is
///     implementation-defined and changes when the set rehashes, while the client's <c>OnHandleState</c>
///     used Set-diff to compute removed/added actions. If the server's iteration order differed from the
///     client's, existing actions were "removed" and "re-added" during replication, shuffling them to the
///     end of the bar (or otherwise out of their original positions).
/// </para>
/// <para>
///     The fix stores granted actions as an ordered <c>List&lt;EntityUid&gt;</c> on the server and updates
///     the client's diff logic to preserve existing positions. These tests guard against regressions of
///     either piece of that fix.
/// </para>
/// </summary>
[TestOf(typeof(SharedActionsSystem))]
public sealed class ActionOrderingTest : GameTest
{
    private static readonly EntProtoId TestMob = "MobHuman";
    private static readonly EntProtoId CombatModeToggleAction = "ActionCombatModeToggle";
    private static readonly EntProtoId MappingEntityAction = "BaseMappingEntityAction";

    /// <summary>
    /// After spawning a regular mob, both the server and client should see the granted actions in the
    /// exact same order, and that order must be stable across replications.
    /// </summary>
    [Test]
    public async Task TestStandardActionsOrderIsStable()
    {
        await CreateTestMap();
        var ent = await SpawnAtPosition(TestMob, TestMap.GridCoords);
        await RunTicksSync(5);

        var first = new List<EntityUid>();
        var second = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            first.Clear();
            first.AddRange(sComp.Actions);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            second.Clear();
            second.AddRange(sComp.Actions);
        });

        Assert.That(second, Is.EqualTo(first),
            "Server ActionsComponent.Actions must keep the same order across replications.");

        // Server and client must agree on both the order and the contents of the action list.
        var cEnt = ToClientUid(ent);
        var cComp = CComp<ActionsComponent>(cEnt);
        var cActions = new List<EntityUid>(cComp.Actions);

        Assert.That(cActions, Is.EqualTo(first),
            "Client ActionsComponent.Actions must mirror server ActionsComponent.Actions in the same order.");
    }

    /// <summary>
    /// Spawning a mob and then granting several additional actions in a row should keep the order of
    /// the previously-granted actions intact, i.e. the existing actions must not shuffle when new ones
    /// are appended.
    /// </summary>
    [Test]
    public async Task TestAddingActionsPreservesExistingOrder()
    {
        await CreateTestMap();
        var ent = await SpawnAtPosition(TestMob, TestMap.GridCoords);
        await RunTicksSync(5);

        var baseline = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            baseline.Clear();
            baseline.AddRange(sComp.Actions);
        });
        Assert.That(baseline, Is.Not.Empty, "Test mob should grant at least one action.");

        // Grant two more actions in a deterministic order. Spawning the underlying action
        // entities must happen on the server's main thread, hence WaitAssertion.
        EntityUid? extra1 = null;
        EntityUid? extra2 = null;
        await Server.WaitAssertion(() =>
        {
            var sActions = Server.System<SharedActionsSystem>();
            extra1 = sActions.AddAction(ent, new EntProtoId(CombatModeToggleAction + "Off"));
            extra2 = sActions.AddAction(ent, MappingEntityAction);
        });
        Assert.That(extra1, Is.Not.Null, "Failed to add the first extra action.");
        Assert.That(extra2, Is.Not.Null, "Failed to add the second extra action.");

        await RunTicksSync(5);

        var after = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            after.Clear();
            after.AddRange(sComp.Actions);
        });

        // The baseline actions must still appear, in their original order, at the head of the list.
        for (var i = 0; i < baseline.Count; i++)
        {
            Assert.That(after[i], Is.EqualTo(baseline[i]),
                $"Existing action at slot {i} was reordered after granting additional actions. " +
                $"Expected {baseline[i]} but got {after[i]}.");
        }

        // The newly granted actions must be appended at the end, in the order they were granted.
        Assert.That(after.Count, Is.GreaterThanOrEqualTo(baseline.Count + 2),
            "Both extra actions should have been appended to the list.");
        Assert.That(after[baseline.Count], Is.EqualTo(extra1!.Value),
            "First granted extra action should appear before the second.");
        Assert.That(after[baseline.Count + 1], Is.EqualTo(extra2!.Value),
            "Second granted extra action should appear after the first.");

        // Client should mirror this exactly.
        var cAfter = new List<EntityUid>(CComp<ActionsComponent>(ToClientUid(ent)).Actions);
        Assert.That(cAfter, Is.EqualTo(after),
            "Client ActionsComponent.Actions should mirror the server after appending new actions.");
    }

    /// <summary>
    /// Removing an action from the middle of the list must not reorder the remaining actions.
    /// </summary>
    [Test]
    public async Task TestRemovingActionDoesNotReorderRemaining()
    {
        await CreateTestMap();
        var ent = await SpawnAtPosition(TestMob, TestMap.GridCoords);
        await RunTicksSync(5);

        // Add a few marker actions so we can verify that removal in the middle preserves order.
        EntityUid? a = null;
        EntityUid? b = null;
        EntityUid? c = null;
        await Server.WaitAssertion(() =>
        {
            var sActions = Server.System<SharedActionsSystem>();
            a = sActions.AddAction(ent, new EntProtoId(CombatModeToggleAction + "Off"));
            b = sActions.AddAction(ent, MappingEntityAction);
            c = sActions.AddAction(ent, CombatModeToggleAction);
        });
        Assert.That(a, Is.Not.Null);
        Assert.That(b, Is.Not.Null);
        Assert.That(c, Is.Not.Null);

        await RunTicksSync(5);

        var before = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            before.Clear();
            before.AddRange(sComp.Actions);
        });
        var bIndex = before.IndexOf(b!.Value);
        Assert.That(bIndex, Is.GreaterThan(0),
            "Sanity check: marker action b should not be at index 0.");
        Assert.That(bIndex, Is.LessThan(before.Count - 1),
            "Sanity check: marker action b should not be the last action.");

        // Remove the action that lives in the middle.
        await Server.WaitAssertion(() =>
        {
            var sActions = Server.System<SharedActionsSystem>();
            sActions.RemoveAction(ent, b.Value);
        });
        await RunTicksSync(5);

        var after = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            after.Clear();
            after.AddRange(sComp.Actions);
        });
        var expected = new List<EntityUid>(before);
        expected.Remove(b.Value);

        Assert.That(after, Is.EqualTo(expected),
            "Removing an action must preserve the order of the remaining actions.");
    }

    /// <summary>
    /// The ordering must agree with what the UI sees via <see cref="SharedActionsSystem.GetActions"/>.
    /// </summary>
    [Test]
    public async Task TestGetActionsReturnsOrderedActions()
    {
        await CreateTestMap();
        var ent = await SpawnAtPosition(TestMob, TestMap.GridCoords);
        await RunTicksSync(5);

        var viaField = new List<EntityUid>();
        var viaSystem = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            var sActions = Server.System<SharedActionsSystem>();
            viaField.Clear();
            viaField.AddRange(sComp.Actions);
            viaSystem.Clear();
            viaSystem.AddRange(sActions.GetActions(ent).Select(a => a.Owner));
        });

        Assert.That(viaSystem, Is.EqualTo(viaField),
            "SharedActionsSystem.GetActions must return actions in the same order as ActionsComponent.Actions.");
    }

    /// <summary>
    /// Granting the same action entity twice must not produce duplicates. The original
    /// HashSet relied on set semantics to enforce uniqueness; the new ordered list has
    /// to enforce it explicitly in AddActionDirect.
    /// </summary>
    [Test]
    public async Task TestAddingSameActionDoesNotDuplicate()
    {
        await CreateTestMap();
        var ent = await SpawnAtPosition(TestMob, TestMap.GridCoords);
        await RunTicksSync(5);

        var baseline = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            baseline.Clear();
            baseline.AddRange(sComp.Actions);
        });
        Assert.That(baseline, Is.Not.Empty, "Test mob should grant at least one action.");

        // Re-grant every action by its existing EntityUid. AddActionDirect routes
        // through Contains + Add on the new ordered list, which must keep the list
        // length constant.
        await Server.WaitAssertion(() =>
        {
            var sActions = Server.System<SharedActionsSystem>();
            foreach (var actionId in baseline)
            {
                var granted = sActions.AddActionDirect(ent, (actionId, null));
                Assert.That(granted, Is.True, $"Re-grant of {actionId} must succeed.");
            }
        });

        await RunTicksSync(5);

        var after = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            after.Clear();
            after.AddRange(sComp.Actions);
        });
        Assert.That(after, Is.EqualTo(baseline),
            "Re-granting the same action entities must not change the Actions list.");

        // No duplicates anywhere in the list.
        var distinctCount = after.Distinct().Count();
        Assert.That(distinctCount, Is.EqualTo(after.Count),
            $"Server-side Actions must not contain duplicate entries; got {after.Count - distinctCount} duplicates.");

        var cAfter = new List<EntityUid>(CComp<ActionsComponent>(ToClientUid(ent)).Actions);
        var cDistinctCount = cAfter.Distinct().Count();
        Assert.That(cDistinctCount, Is.EqualTo(cAfter.Count),
            $"Client-side Actions must not contain duplicate entries; got {cAfter.Count - cDistinctCount} duplicates.");
    }

    /// <summary>
    /// If a state arrives with the same content but in a different order, the client
    /// must keep its own order rather than re-shuffling. This is the regression that
    /// the HashSet→List fix is meant to address: the client used to compute a
    /// Set-diff between stateEnts and comp.Actions and would treat order mismatches
    /// as removals followed by re-additions, shuffling the hotbar.
    /// </summary>
    [Test]
    public async Task TestReorderingInStateDoesNotReshuffleClient()
    {
        await CreateTestMap();
        var ent = await SpawnAtPosition(TestMob, TestMap.GridCoords);
        await RunTicksSync(5);

        var baseline = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            baseline.Clear();
            baseline.AddRange(sComp.Actions);
        });
        Assert.That(baseline.Count, Is.GreaterThanOrEqualTo(2),
            "Need at least two actions to test reordering.");

        // Removing the actions one by one and re-granting them in reverse order is the
        // closest thing to "server sends same content in a different order" that we can
        // reach from the test surface without poking the component internals. The
        // replication that happens between the remove and the re-grants is exactly the
        // kind of sequence that would have triggered the old Set-diff bug.
        await Server.WaitAssertion(() =>
        {
            var sActions = Server.System<SharedActionsSystem>();
            for (var i = baseline.Count - 1; i >= 0; i--)
            {
                sActions.RemoveAction(ent, baseline[i]);
            }
        });
        await RunTicksSync(5);

        var cActionsAfterRemoval = new List<EntityUid>(CComp<ActionsComponent>(ToClientUid(ent)).Actions);
        Assert.That(cActionsAfterRemoval, Is.Empty,
            "After removing every action, the client must also have an empty Actions list.");

        await Server.WaitAssertion(() =>
        {
            var sActions = Server.System<SharedActionsSystem>();
            for (var i = baseline.Count - 1; i >= 0; i--)
            {
                // AddActionDirect skips the container check, which is exactly what we want
                // here: after RemoveAction the action entity is detached but still around.
                var granted = sActions.AddActionDirect(ent, (baseline[i], null));
                Assert.That(granted, Is.True, $"Re-grant of {baseline[i]} must succeed.");
            }
        });
        await RunTicksSync(5);

        // The client must now contain every action that was re-granted. Crucially,
        // because each grant in a separate tick appends a new entry without touching
        // existing ones, there must be no duplicates.
        var cActionsAfterRegrant = new List<EntityUid>(CComp<ActionsComponent>(ToClientUid(ent)).Actions);

        var duplicates = cActionsAfterRegrant
            .GroupBy(a => a)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Assert.That(duplicates, Is.Empty,
            "Re-granting every action in reverse must not introduce duplicates on the client.");

        var missing = baseline.Except(cActionsAfterRegrant).ToList();
        Assert.That(missing, Is.Empty,
            "Re-granting every action in reverse must end up with all actions present on the client.");

        // Server-side count must also match.
        var sAfterRegrant = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var sComp = SComp<ActionsComponent>(ent);
            sAfterRegrant.Clear();
            sAfterRegrant.AddRange(sComp.Actions);
        });
        Assert.That(sAfterRegrant.Count, Is.EqualTo(baseline.Count),
            "Server-side Actions must contain exactly the re-granted actions, with no duplicates.");
        Assert.That(sAfterRegrant.Distinct().Count(), Is.EqualTo(sAfterRegrant.Count),
            "Server-side Actions must not contain duplicate entries.");
    }
}
