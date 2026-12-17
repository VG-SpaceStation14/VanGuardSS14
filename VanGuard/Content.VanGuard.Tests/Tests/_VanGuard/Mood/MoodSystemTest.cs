using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._VanGuard.Mood;
using Content.Server.Body.Systems;
using Content.Shared._VanGuard.Mood;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._VanGuard.Mood;

[TestFixture]
[TestOf(typeof(MoodSystem))]
public sealed class MoodSystemTest : GameTest
{
    [TestPrototypes]
    private const string MoodTestPrototypes = @"
- type: entity
  id: MoodTestDummy
  name: mood test dummy
  components:
  - type: Mood
  - type: MobState
    allowedStates:
    - Alive
  - type: Alerts
";

    [SidedDependency(Side.Server)] private readonly MoodSystem _mood = default!;
    [SidedDependency(Side.Server)] private readonly AlertsSystem _alerts = default!;
    [SidedDependency(Side.Server)] private readonly SatiationSystem _satiation = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly ILocalizationManager _localization = default!;

    private static readonly ProtoId<DamageTypePrototype> BluntDamage = "Blunt";
    private static readonly SatiationValue Starving = "Starving";
    private static readonly SatiationValue Okay = "Okay";

    [Test, RunOnSide(Side.Server)]
    public void CoreEffectsReplaceRefreshAndUpdateAlert()
    {
        var dummy = SSpawn("MoodTestDummy");
        var mood = SComp<MoodComponent>(dummy);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mood.CurrentValue, Is.EqualTo(50f));
            Assert.That(mood.CurrentBand, Is.EqualTo(2));
            Assert.That(_alerts.IsShowingAlert(dummy, "VGMoodNeutral"), Is.True);
        }

        Assert.That(_mood.TryAddEffect(dummy, "VGMoodHug"), Is.True);
        Assert.That(_mood.TryAddEffect(dummy, "VGMoodPet"), Is.True);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mood.CurrentValue, Is.EqualTo(60f));
            Assert.That(mood.CurrentBand, Is.EqualTo(3));
            Assert.That(_alerts.IsShowingAlert(dummy, "VGMoodGood"), Is.True);
        }

        Assert.That(_mood.TryAddEffect(dummy, "VGMoodHungerPeckish"), Is.True);
        Assert.That(_mood.TryAddEffect(dummy, "VGMoodHungerStarving"), Is.True);

        Assert.That(_mood.GetActiveEffect(dummy, "VGMoodHunger")?.Id, Is.EqualTo("VGMoodHungerStarving"));
        Assert.That(_mood.RemoveEffect(dummy, "VGMoodHungerPeckish"), Is.False);
        Assert.That(_mood.RemoveEffect(dummy, "VGMoodHug"), Is.True);
        Assert.That(_mood.RemoveEffect(dummy, "VGMoodPet"), Is.True);
        Assert.That(_mood.RemoveEffect(dummy, "VGMoodHungerStarving"), Is.True);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mood.CurrentValue, Is.EqualTo(50f));
            Assert.That(mood.CurrentBand, Is.EqualTo(2));
            Assert.That(_alerts.IsShowingAlert(dummy, "VGMoodNeutral"), Is.True);
        }
    }

    [Test, RunOnSide(Side.Server)]
    public void MoodChatStringsFormatPlaceholders()
    {
        var header = _localization.GetString(
            "vg-mood-chat-header",
            ("band", "BAND"),
            ("description", "DESCRIPTION"));
        var effect = _localization.GetString(
            "vg-mood-chat-effect",
            ("name", "NAME"),
            ("value", "+5"),
            ("description", "DESCRIPTION"));
        var timed = _localization.GetString(
            "vg-mood-chat-effect-timed",
            ("name", "NAME"),
            ("value", "+5"),
            ("remaining", "01:00"),
            ("description", "DESCRIPTION"));
        var examine = _localization.GetString(
            "vg-mood-examine-self",
            ("band", "BAND"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(header, Does.Contain("BAND").And.Contain("DESCRIPTION").And.Not.Contain("{"));
            Assert.That(effect, Does.Contain("NAME").And.Contain("+5").And.Contain("DESCRIPTION").And.Not.Contain("{"));
            Assert.That(timed, Does.Contain("NAME").And.Contain("+5").And.Contain("01:00").And.Contain("DESCRIPTION").And.Not.Contain("{"));
            Assert.That(examine, Does.Contain("BAND").And.Not.Contain("{"));
        }
    }

    [Test, RunOnSide(Side.Server)]
    public void MoodModifierScalesPositiveAndNegativeContributions()
    {
        var dummy = SSpawn("MoodTestDummy");
        var modifier = SEntMan.EnsureComponent<MoodModifierComponent>(dummy);
        modifier.PositiveMultiplier = 1.5f;
        modifier.NegativeMultiplier = 1.25f;

        Assert.That(_mood.TryAddEffect(dummy, "VGMoodHug"), Is.True);
        Assert.That(_mood.TryAddEffect(dummy, "VGMoodPet"), Is.True);

        // 50 + (5 * 1.5) + (5 * 1.5) = 65: an optimist reaches the high band with both socials.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SComp<MoodComponent>(dummy).CurrentValue, Is.EqualTo(65f).Within(0.001f));
            Assert.That(SComp<MoodComponent>(dummy).CurrentBand, Is.EqualTo(4));
            Assert.That(_alerts.IsShowingAlert(dummy, "VGMoodHigh"), Is.True);
        }

        Assert.That(_mood.TryAddEffect(dummy, "VGMoodSlipped"), Is.True);
        Assert.That(SComp<MoodComponent>(dummy).CurrentValue, Is.EqualTo(62.5f).Within(0.001f));
        Assert.That(SComp<MoodComponent>(dummy).CurrentBand, Is.EqualTo(3));
    }

    [Test]
    public async Task TimedEffectExpires()
    {
        var dummy = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            dummy = SSpawn("MoodTestDummy");
            var mood = SComp<MoodComponent>(dummy);

            Assert.That(_mood.TryAddEffect(dummy, "VGMoodHug", duration: TimeSpan.FromSeconds(0.1f)), Is.True);
            Assert.That(mood.CurrentValue, Is.EqualTo(55f));
        });

        // Run from the test thread: running this inside RunOnSide would block the server loop it waits on.
        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_mood.GetActiveEffect(dummy, "VGMoodSocialHug"), Is.Null);
            Assert.That(SComp<MoodComponent>(dummy).CurrentValue, Is.EqualTo(50f));
        });
    }

    [Test, RunOnSide(Side.Server)]
    public void SatiationFactorFollowsHungerThresholds()
    {
        var human = SSpawn("MobHuman");
        var satiation = SComp<SatiationComponent>(human);

        _satiation.SetValue((human, satiation), SatiationSystem.Hunger, Starving);
        Assert.That(_mood.GetActiveEffect(human, "VGMoodHunger")?.Id, Is.EqualTo("VGMoodHungerStarving"));

        _satiation.SetValue((human, satiation), SatiationSystem.Hunger, Okay);
        Assert.That(_mood.GetActiveEffect(human, "VGMoodHunger"), Is.Null);
    }

    [Test, RunOnSide(Side.Server)]
    public void HealthFactorFollowsDamageBands()
    {
        var human = SSpawn("MobHuman");
        var blunt = SProtoMan.Index(BluntDamage);
        _damageable.TryChangeDamage(
            human,
            new DamageSpecifier(blunt, 50),
            ignoreResistances: true,
            interruptsDoAfters: false);

        Assert.That(_mood.GetActiveEffect(human, "VGMoodHealth")?.Id, Is.EqualTo("VGMoodHealthSevere"));
    }

    [Test, RunOnSide(Side.Server)]
    public void SocialInteractionsGrantMoodToTargetAndPetter()
    {
        var user = SSpawn("MobHuman");
        var target = SSpawn("MobHuman");
        var hugEvent = new InteractionSuccessEvent(user);
        SEntMan.EventBus.RaiseLocalEvent(target, ref hugEvent);
        Assert.That(_mood.GetActiveEffect(target, "VGMoodSocialHug")?.Id, Is.EqualTo("VGMoodHug"));

        var animal = SSpawn("MobCat");
        var petEvent = new InteractionSuccessEvent(user);
        SEntMan.EventBus.RaiseLocalEvent(animal, ref petEvent);
        Assert.That(_mood.GetActiveEffect(user, "VGMoodSocialPet")?.Id, Is.EqualTo("VGMoodPet"));
    }

    [Test, RunOnSide(Side.Server)]
    public void FireAndSuffocationFactorsFollowEvents()
    {
        var human = SSpawn("MobHuman");
        Assume.That(STryComp<FlammableComponent>(human, out _), Is.True);
        Assume.That(STryComp<Content.Server.Body.Components.RespiratorComponent>(human, out _), Is.True);

        var ignited = new IgnitedEvent();
        SEntMan.EventBus.RaiseLocalEvent(human, ref ignited);
        Assert.That(_mood.GetActiveEffect(human, "VGMoodFire")?.Id, Is.EqualTo("VGMoodOnFire"));

        var extinguished = new ExtinguishedEvent();
        SEntMan.EventBus.RaiseLocalEvent(human, ref extinguished);
        Assert.That(_mood.GetActiveEffect(human, "VGMoodFire"), Is.Null);

        var suffocation = new SuffocationEvent();
        SEntMan.EventBus.RaiseLocalEvent(human, ref suffocation);
        Assert.That(_mood.GetActiveEffect(human, "VGMoodSuffocation")?.Id, Is.EqualTo("VGMoodSuffocating"));

        var stopSuffocation = new StopSuffocatingEvent();
        SEntMan.EventBus.RaiseLocalEvent(human, ref stopSuffocation);
        Assert.That(_mood.GetActiveEffect(human, "VGMoodSuffocation"), Is.Null);
    }
}
