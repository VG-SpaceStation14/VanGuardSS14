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

    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _sActions = default!;
    [SidedDependency(Side.Client)] private readonly SharedActionsSystem _cActions = default!;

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

        var sComp = SComp<ActionsComponent>(ent);

        // Read order twice with a few ticks in between; the state is replicated every tick so if the
        // order is unstable the second sample is likely to differ from the first.
        var first = new List<EntityUid>(sComp.Actions);
        await RunTicksSync(5);
        var second = new List<EntityUid>(sComp.Actions);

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

        var sComp = SComp<ActionsComponent>(ent);

        // Grab the initial order. This includes the combat-mode toggle and any other actions granted
        // by mob spawn.
        var baseline = new List<EntityUid>(sComp.Actions);
        Assert.That(baseline, Is.Not.Empty, "Test mob should grant at least one action.");

        // Grant two more actions in a deterministic order and tick the simulation so the dirty state
        // replicates to the client.
        var extra1 = _sActions.AddAction(ent, new EntProtoId(CombatModeToggleAction + "Off"));
        Assert.That(extra1, Is.Not.Null, "Failed to add the first extra action.");
        var extra2 = _sActions.AddAction(ent, MappingEntityAction);
        Assert.That(extra2, Is.Not.Null, "Failed to add the second extra action.");

        await RunTicksSync(5);

        var after = new List<EntityUid>(sComp.Actions);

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
        Assert.That(after[baseline.Count], Is.EqualTo(extra1),
            "First granted extra action should appear before the second.");
        Assert.That(after[baseline.Count + 1], Is.EqualTo(extra2),
            "Second granted extra action should appear after the first.");

        // Client should mirror this exactly.
        var cEnt = ToClientUid(ent);
        var cAfter = new List<EntityUid>(CComp<ActionsComponent>(cEnt).Actions);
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

        var sComp = SComp<ActionsComponent>(ent);

        // Add a few marker actions so we can verify that removal in the middle preserves order.
        var a = _sActions.AddAction(ent, new EntProtoId(CombatModeToggleAction + "Off"));
        var b = _sActions.AddAction(ent, MappingEntityAction);
        var c = _sActions.AddAction(ent, CombatModeToggleAction);
        Assert.That(a, Is.Not.Null);
        Assert.That(b, Is.Not.Null);
        Assert.That(c, Is.Not.Null);

        await RunTicksSync(5);

        var before = new List<EntityUid>(sComp.Actions);
        var bIndex = before.IndexOf(b!.Value);
        Assert.That(bIndex, Is.GreaterThan(0),
            "Sanity check: marker action b should not be at index 0.");
        Assert.That(bIndex, Is.LessThan(before.Count - 1),
            "Sanity check: marker action b should not be the last action.");

        // Remove the action that lives in the middle.
        _sActions.RemoveAction(ent, b.Value);
        await RunTicksSync(5);

        var after = new List<EntityUid>(sComp.Actions);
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

        var sComp = SComp<ActionsComponent>(ent);
        var viaField = new List<EntityUid>(sComp.Actions);
        var viaSystem = new List<EntityUid>(_sActions.GetActions(ent).Select(a => a.Owner));

        Assert.That(viaSystem, Is.EqualTo(viaField),
            "SharedActionsSystem.GetActions must return actions in the same order as ActionsComponent.Actions.");
    }
}
