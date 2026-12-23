#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Mind;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Actions;

/// <summary>
///     Regression coverage for the actual action bar, not only for the replicated component.
///     Species-specific actions can be granted after the bar is first populated; the bar must
///     still end up in the same priority order as actions that were present from the start.
/// </summary>
[TestFixture]
public sealed class ActionUiOrderingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false };

    private static readonly EntProtoId ScreamAction = "ActionScream";
    private static readonly EntProtoId FireStarterAction = "ActionFireStarter";

    [SidedDependency(Side.Client)] private IUserInterfaceManager _cUi = null!;

    private List<string> ReadActionBar()
    {
        var bar = _cUi.GetActiveUIWidgetOrNull<ActionsBar>();
        Assert.That(bar, Is.Not.Null, "the active gameplay screen must expose the action bar");

        return bar!.ActionsContainer.GetButtons()
            .Where(button => button.Action is not null)
            .Select(button =>
            {
                var action = button.Action!.Value;
                return CEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID ?? "<null>";
            })
            .ToList();
    }

    private async Task<List<string>> GetActionBarOrder()
    {
        var order = new List<string>();
        await Client.WaitAssertion(() => order = ReadActionBar());
        return order;
    }

    private async Task<EntityUid> SpawnAndControlMob(string species)
    {
        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            mob = SSpawn(species);
            Server.System<MindSystem>().ControlMob(ServerSession!.UserId, mob);
        });

        await RunTicksSync(20);
        return mob;
    }

    private static EntityUid? FindAction(ActionsComponent actions, IEntityManager entMan, string prototypeId)
    {
        return actions.Actions.FirstOrDefault(action =>
            entMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == prototypeId);
    }

    /// <summary>
    ///     Tail and other species actions have the default priority (0). The standard scream
    ///     action has a lower priority value, so the hotbar must remain
    ///     [combat, scream, ...species actions] regardless of the order in which those actions
    ///     were granted or arrived over the network.
    /// </summary>
    [Test]
    public async Task SpeciesActionsKeepStandardActionBarOrder()
    {
        await RunTicksSync(15);

        var species = new[]
        {
            (Prototype: "MobHuman", SpeciesActions: new string[0]),
            (Prototype: "MobReptilian", SpeciesActions: new[] { "ActionToggleWagging" }),
            (Prototype: "MobVulpkanin", SpeciesActions: new[] { "ActionToggleWaggingVulpkanin", "ActionVulpkaninGravityJump" }),
            (Prototype: "MobVox", SpeciesActions: new[] { "ActionToggleWagging" }),
            (Prototype: "MobTajaran", SpeciesActions: new[] { "ActionToggleWagging" }),
        };

        foreach (var (prototype, speciesActions) in species)
        {
            await SpawnAndControlMob(prototype);
            var order = await GetActionBarOrder();

            Assert.That(order, Is.Not.Empty, $"{prototype} has no action bar buttons");
            Assert.That(order[0], Is.EqualTo("ActionCombatModeToggle"),
                $"{prototype}: combat mode must stay first");
            Assert.That(order, Does.Contain("ActionScream"),
                $"{prototype}: the standard scream action is missing from the bar");
            Assert.That(order[1], Is.EqualTo("ActionScream"),
                $"{prototype}: the standard scream action must stay before species actions");

            foreach (var speciesAction in speciesActions)
            {
                Assert.That(order, Does.Contain(speciesAction),
                    $"{prototype}: missing species action {speciesAction}");
                Assert.That(order.IndexOf(speciesAction), Is.GreaterThan(1),
                    $"{prototype}: species action {speciesAction} must not displace standard actions");
            }
        }
    }

    /// <summary>
    ///     A late-arriving action with a priority between the standard scream and a species
    ///     action must be inserted into its proper slot, not appended to the end of the bar.
    /// </summary>
    [Test]
    public async Task LateActionIsInsertedByPriority()
    {
        await RunTicksSync(15);
        var mob = await SpawnAndControlMob("MobReptilian");

        var initial = await GetActionBarOrder();
        Assert.That(initial, Is.EqualTo(new[]
        {
            "ActionCombatModeToggle",
            "ActionScream",
            "ActionToggleWagging",
        }), "the initial species bar must be ordered by action priority");

        await Server.WaitAssertion(() =>
        {
            EntityUid? fireStarter = null;
            Server.System<SharedActionsSystem>().AddAction(mob, ref fireStarter, FireStarterAction);
            Assert.That(fireStarter, Is.Not.Null);
        });

        await RunTicksSync(20);
        var after = await GetActionBarOrder();

        Assert.That(after, Is.EqualTo(new[]
        {
            "ActionCombatModeToggle",
            "ActionScream",
            "ActionFireStarter",
            "ActionToggleWagging",
        }), "a late action must be inserted by priority instead of being appended");
    }

    /// <summary>
    ///     Re-granting the standard scream action after it was removed must place it back
    ///     before the species action instead of leaving it at the end of the bar.
    /// </summary>
    [Test]
    public async Task LateStandardActionIsInsertedBeforeSpeciesActions()
    {
        await RunTicksSync(15);
        var mob = await SpawnAndControlMob("MobReptilian");

        await Server.WaitAssertion(() =>
        {
            var actions = Server.System<SharedActionsSystem>();
            var scream = FindAction(SComp<ActionsComponent>(mob), SEntMan, "ActionScream");
            Assert.That(scream, Is.Not.Null);
            actions.RemoveAction(mob, scream!.Value);
        });

        await RunTicksSync(20);
        var withoutScream = await GetActionBarOrder();
        Assert.That(withoutScream, Does.Not.Contain("ActionScream"));

        await Server.WaitAssertion(() =>
        {
            EntityUid? scream = null;
            Server.System<SharedActionsSystem>().AddAction(mob, ref scream, ScreamAction);
            Assert.That(scream, Is.Not.Null);
        });

        await RunTicksSync(20);
        var restored = await GetActionBarOrder();

        Assert.That(restored, Is.EqualTo(new[]
        {
            "ActionCombatModeToggle",
            "ActionScream",
            "ActionToggleWagging",
        }), "the late standard action must be inserted before species actions");
    }
}
