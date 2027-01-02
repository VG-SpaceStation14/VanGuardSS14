#nullable enable
using System.Linq;
using Content.Client._VanGuard.Medicine.Anatomy;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Mind;
using Content.Shared.CombatMode;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared._VanGuard.Medicine.Targeting;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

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



    [Test]
    public async Task TargetingIsRestoredWhenCombatModeStartsAfterMind()
    {
        var map = await Pair.CreateTestMap();
        await RunTicksSync(15);

        EntityUid mob = default;
        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<CombatModeComponent>(mob);
        });
        await Server.WaitPost(() => Server.System<MindSystem>().ControlMob(ServerSession!.UserId, mob));
        await RunTicksSync(20);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<TargetingComponent>(mob), Is.False,
                "without combat mode there should be no targeting component yet"));

        await Server.WaitPost(() => SEntMan.EnsureComponent<CombatModeComponent>(mob));
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<TargetingComponent>(mob), Is.True,
                "starting combat mode after the mind was attached must restore targeting"));
    }

    [Test]
    public async Task WingAndTailZonesAreSelectableForTheirSpecies()
    {
        var map = await Pair.CreateTestMap();
        await RunTicksSync(15);

        // Humans have no organ, but the old VG selector still allows aiming at a wing/tail
        // zone; damage then falls back through the part's parent (torso).
        await Client.WaitAssertion(() =>
        {
            var target = GetTargeting();
            Assert.That(target.Zones.Any(z => z.Part == "Tail" && z.Enabled), Is.True,
                "the tail zone should remain selectable even without a tail organ");
            Assert.That(target.Zones.Any(z => z.Part == "Wing" && z.Enabled), Is.True,
                "the wing zone should remain selectable even without a wing organ");
        });

        EntityUid moth = default;
        EntityUid vulp = default;
        await Server.WaitPost(() =>
        {
            moth = SSpawnAtPosition("MobMoth", map.GridCoords);
            vulp = SSpawnAtPosition("MobVulpkanin", map.GridCoords);
            var profiles = Server.System<HumanoidProfileSystem>();
            profiles.ApplyProfileTo(moth,
                HumanoidCharacterProfile.DefaultWithSpecies(new ProtoId<SpeciesPrototype>("Moth"), Sex.Unsexed));
            profiles.ApplyProfileTo(vulp,
                HumanoidCharacterProfile.DefaultWithSpecies(new ProtoId<SpeciesPrototype>("Vulpkanin"), Sex.Unsexed));
        });

        await Server.WaitPost(() => Server.System<MindSystem>().ControlMob(ServerSession!.UserId, moth));
        await RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            var target = GetTargeting();
            Assert.That(target.Zones.Any(z => z.Part == "Wing" && z.Enabled), Is.True,
                "a moth's wings must be present and selectable in the targeting doll");
        });

        await Server.WaitPost(() => Server.System<MindSystem>().ControlMob(ServerSession!.UserId, vulp));
        await RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            var target = GetTargeting();
            Assert.That(target.Zones.Any(z => z.Part == "Tail" && z.Enabled), Is.True,
                "a vulpkanin's tail must be present and selectable in the targeting doll");
        });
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
