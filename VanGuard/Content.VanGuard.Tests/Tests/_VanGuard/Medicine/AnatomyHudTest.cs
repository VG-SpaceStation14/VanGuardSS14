#nullable enable
using Content.Client._VanGuard.Medicine.Anatomy;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Mind;
using Content.Shared.CCVar;
using Content.Shared._VanGuard.Medicine.Targeting;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Covers the anatomical HUD across UI layout changes and local player changes. The screens are
///     recreated when the layout setting changes, so the controller has to bind to the new widgets;
///     the widgets are also only meaningful for a mind-controlled entity with a targeting component.
/// </summary>
[TestFixture]
[TestOf(typeof(AnatomyUiController))]
public sealed class AnatomyHudTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false };

    [SidedDependency(Side.Client)] private IUserInterfaceManager _cUi = null!;

    [Test]
    public async Task HudFollowsScreenRebuildAndTargetingComponent()
    {
        await RunTicksSync(15);

        EntityUid player = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession, Is.Not.Null);
            Assert.That(ServerSession!.AttachedEntity, Is.Not.Null, "the gameplay test needs an attached player");
            player = ServerSession.AttachedEntity!.Value;
            Assert.That(SEntMan.HasComponent<TargetingComponent>(player), Is.True,
                "a mind-controlled human must expose the targeting component");
        });

        var firstTarget = default(TargetingControl);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_cUi.ActiveScreen, Is.TypeOf<DefaultGameScreen>());
            firstTarget = GetTargeting();
            AssertHudShown();
        });

        await SetLayout(nameof(ScreenType.Separated));
        await Client.WaitAssertion(() =>
        {
            Assert.That(_cUi.ActiveScreen, Is.TypeOf<SeparatedChatGameScreen>());
            var target = GetTargeting();
            Assert.That(target, Is.Not.SameAs(firstTarget), "the screen switch must create new widgets");
            AssertHudShown();
            firstTarget = target;
        });

        await SetLayout(nameof(ScreenType.Default));
        await Client.WaitAssertion(() =>
        {
            Assert.That(_cUi.ActiveScreen, Is.TypeOf<DefaultGameScreen>());
            var target = GetTargeting();
            Assert.That(target, Is.Not.SameAs(firstTarget));
            AssertHudShown();
        });

        // Repeated layout toggles must keep rebinding: the screen instances are cached, but each
        // load still produces a fresh active screen and the controller must unhide/populate it.
        for (var i = 0; i < 4; i++)
        {
            await SetLayout(i % 2 == 0 ? nameof(ScreenType.Separated) : nameof(ScreenType.Default));
            await Client.WaitAssertion(() =>
            {
                AssertHudShown();
            });
        }

        EntityUid ghost = default;
        await Server.WaitPost(() => ghost = SSpawn("MobObserver"));
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<TargetingComponent>(ghost), Is.False,
                "a ghost must not carry the component that shows the targeting HUD");
            Server.System<MindSystem>().ControlMob(ServerSession!.UserId, ghost);
        });

        await RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(ghost));
            Assert.That(SEntMan.HasComponent<TargetingComponent>(ghost), Is.False);
            Assert.That(SEntMan.HasComponent<TargetingComponent>(player), Is.False,
                "losing the mind must take the component away from the previous body");
        });
        await Client.WaitAssertion(() =>
        {
            var target = GetTargeting();
            Assert.That(target.Visible, Is.False, "the selector must be hidden for a ghost");
            Assert.That(target.Zones, Is.Empty);
            Assert.That(GetDoll().Visible, Is.False, "the health doll must be hidden for a ghost");
            Assert.That(GetDoll().Layers, Is.Empty);
        });

        await Server.WaitAssertion(() => Server.System<MindSystem>().ControlMob(ServerSession!.UserId, player));
        await RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(player));
            Assert.That(SEntMan.HasComponent<TargetingComponent>(player), Is.True,
                "returning to the body must restore the targeting component");
        });
        await Client.WaitAssertion(AssertHudShown);
    }

    private void AssertHudShown()
    {
        var target = GetTargeting();
        Assert.That(target.Visible, Is.True, "the targeting selector must be visible");
        Assert.That(target.VisibleInTree, Is.True, "the targeting selector must be in the visible control tree");
        Assert.That(target.IsInsideTree, Is.True);
        Assert.That(target.Parent, Is.Not.Null);
        Assert.That(target.Size.X, Is.GreaterThan(0f), "the targeting selector must have layout width");
        Assert.That(target.Size.Y, Is.GreaterThan(0f), "the targeting selector must have layout height");
        Assert.That(target.Zones, Is.Not.Empty, "the targeting zones must be built for the active player");

        var doll = GetDoll();
        Assert.That(doll.Visible, Is.True, "the health doll must be visible");
        Assert.That(doll.VisibleInTree, Is.True, "the health doll must be in the visible control tree");
        Assert.That(doll.Layers, Is.Not.Empty, "the health doll must be populated");
    }

    private async Task SetLayout(string layout)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.UILayout, layout));
        await RunTicksSync(15);
    }

    private TargetingControl GetTargeting()
    {
        var target = _cUi.GetActiveUIWidgetOrNull<TargetingControl>();
        Assert.That(target, Is.Not.Null, "the active screen must expose a targeting widget");
        return target!;
    }

    private HealthDollGui GetDoll()
    {
        var doll = _cUi.GetActiveUIWidgetOrNull<HealthDollGui>();
        Assert.That(doll, Is.Not.Null, "the active screen must expose a health doll");
        return doll!;
    }
}
