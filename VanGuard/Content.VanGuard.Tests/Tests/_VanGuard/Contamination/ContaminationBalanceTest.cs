#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Standing;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Contamination;

[TestFixture]
[NonParallelizable]
public sealed class ContaminationBalanceTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";
    private static readonly ProtoId<ReagentPrototype> JuiceReagent = "JuiceWatermelon";
    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task SingleSplashLeavesSpotsAndRepeatedSplashesBuildUp()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() => mob = SSpawnAtPosition("MobHuman", map.GridCoords));
        await RunTicksSync(3);

        var levels = new List<float>();

        await Server.WaitPost(() =>
        {
            var reactive = SEntMan.System<ReactiveSystem>();
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);

            for (var i = 0; i < 12; i++)
            {
                reactive.DoEntityReaction(mob, new Solution("Blood", 20), ReactionMethod.Touch);
                levels.Add(contamination.Level);
            }
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(levels[0], Is.GreaterThan(0f), "a splash must leave a visible stain");
            Assert.That(levels[0], Is.LessThan(ContaminationRules.PatchedThreshold),
                "one splash must only leave a few spots, not separate patches over the whole body");
            Assert.That(levels[1], Is.GreaterThan(levels[0]), "repeated contact must add more grime");
            Assert.That(levels[1] - levels[0], Is.LessThan(levels[0]),
                "each further contact must add less than the first one");
            Assert.That(levels[^1], Is.GreaterThanOrEqualTo(ContaminationRules.HeavyThreshold),
                "enough repeated contact must still lead to a heavy stain");
        });
    }

    [Test]
    public async Task SoftSurfacesAbsorbMoreAndWashSlower()
    {
        var map = await Pair.CreateTestMap();
        EntityUid suit = default;
        EntityUid crowbar = default;
        float suitBefore = 0f;
        float crowbarBefore = 0f;
        float suitAfter = 0f;
        float crowbarAfter = 0f;

        await Server.WaitPost(() =>
        {
            suit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.System<SharedContaminationSystem>();
            var suitComp = SEntMan.EnsureComponent<ContaminationComponent>(suit);
            var crowbarComp = SEntMan.EnsureComponent<ContaminationComponent>(crowbar);

            contamination.TryExposeContamination(
                (suit, suitComp), 0.3f, Color.Red, BloodReagent, null, ContaminationPattern.Splash);
            contamination.TryExposeContamination(
                (crowbar, crowbarComp), 0.3f, Color.Red, BloodReagent, null, ContaminationPattern.Splash);
        });

        await Server.WaitAssertion(() =>
        {
            var suitComp = SEntMan.GetComponent<ContaminationComponent>(suit);
            var crowbarComp = SEntMan.GetComponent<ContaminationComponent>(crowbar);

            Assert.That(suitComp.Surface, Is.EqualTo(ContaminationSurfaceKind.Soft));
            Assert.That(crowbarComp.Surface, Is.EqualTo(ContaminationSurfaceKind.Hard));
            Assert.That(suitComp.Level, Is.GreaterThan(crowbarComp.Level),
                "cloth must absorb more of the same splash than a steel tool");

            suitBefore = suitComp.Level;
            crowbarBefore = crowbarComp.Level;
        });

        await Server.WaitPost(() =>
        {
            var contamination = SEntMan.System<SharedContaminationSystem>();
            var suitComp = SEntMan.GetComponent<ContaminationComponent>(suit);
            var crowbarComp = SEntMan.GetComponent<ContaminationComponent>(crowbar);

            contamination.TryWash((suit, suitComp), 0.05f);
            contamination.TryWash((crowbar, crowbarComp), 0.05f);

            suitAfter = suitComp.Level;
            crowbarAfter = crowbarComp.Level;
        });

        await Server.WaitAssertion(() =>
        {
            var suitRemoved = (suitBefore - suitAfter) / suitBefore;
            var crowbarRemoved = (crowbarBefore - crowbarAfter) / crowbarBefore;

            Assert.That(crowbarRemoved, Is.GreaterThan(suitRemoved),
                "the same wash must remove a larger share from a smooth hard surface than from cloth");
        });
    }

    [Test]
    public async Task BloodStainsMoreStronglyThanJuiceOnTheSameSurface()
    {
        var map = await Pair.CreateTestMap();
        EntityUid bloodied = default;
        EntityUid juicy = default;

        await Server.WaitPost(() =>
        {
            bloodied = SSpawnAtPosition("Crowbar", map.GridCoords);
            juicy = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.System<SharedContaminationSystem>();
            var bloodComp = SEntMan.EnsureComponent<ContaminationComponent>(bloodied);
            var juiceComp = SEntMan.EnsureComponent<ContaminationComponent>(juicy);

            contamination.TryExposeContamination(
                (bloodied, bloodComp), 0.2f, Color.Red, BloodReagent, null, ContaminationPattern.Splash);
            contamination.TryExposeContamination(
                (juicy, juiceComp), 0.2f, Color.Orange, JuiceReagent, null, ContaminationPattern.Splash);
        });

        await Server.WaitAssertion(() =>
        {
            var bloodComp = SEntMan.GetComponent<ContaminationComponent>(bloodied);
            var juiceComp = SEntMan.GetComponent<ContaminationComponent>(juicy);

            Assert.That(bloodComp.Level, Is.GreaterThan(juiceComp.Level),
                "blood must leave a stronger stain than an ordinary drink of the same volume");
        });
    }

    [Test]
    public async Task SameContactOnTwoItemsLeavesDifferentPatternSeeds()
    {
        var map = await Pair.CreateTestMap();
        EntityUid first = default;
        EntityUid second = default;

        await Server.WaitPost(() =>
        {
            first = SSpawnAtPosition("Crowbar", map.GridCoords);
            second = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.System<SharedContaminationSystem>();
            var firstComp = SEntMan.EnsureComponent<ContaminationComponent>(first);
            var secondComp = SEntMan.EnsureComponent<ContaminationComponent>(second);

            contamination.TryExposeContamination(
                (first, firstComp), 0.2f, Color.Red, BloodReagent, null, ContaminationPattern.Splash);
            contamination.TryExposeContamination(
                (second, secondComp), 0.2f, Color.Red, BloodReagent, null, ContaminationPattern.Splash);
        });

        await Server.WaitAssertion(() =>
        {
            var firstComp = SEntMan.GetComponent<ContaminationComponent>(first);
            var secondComp = SEntMan.GetComponent<ContaminationComponent>(second);

            Assert.That(firstComp.PatternSeed, Is.GreaterThanOrEqualTo(0));
            Assert.That(secondComp.PatternSeed, Is.GreaterThanOrEqualTo(0));
            Assert.That(firstComp.PatternSeed, Is.Not.EqualTo(secondComp.PatternSeed),
                "two items hit by the same contact must not draw an identical stain");
            Assert.That(firstComp.Pattern, Is.EqualTo(ContaminationPattern.Splash));
            Assert.That(secondComp.Pattern, Is.EqualTo(ContaminationPattern.Splash));
        });
    }

    [Test]
    public async Task FullBodySoilingStainsCarriedGearButNotContainerContents()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid jumpsuit = default;
        EntityUid backpack = default;
        EntityUid belt = default;
        EntityUid pen = default;
        EntityUid storedCrowbar = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            jumpsuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            belt = SSpawnAtPosition("ClothingBeltUtility", map.GridCoords);
            pen = SSpawnAtPosition("Pen", map.GridCoords);
            storedCrowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(mob, mob, jumpsuit, "jumpsuit", silent: true), Is.True);
            Assert.That(inventory.TryEquip(mob, mob, backpack, "back", silent: true), Is.True);
            Assert.That(inventory.TryEquip(mob, mob, belt, "belt", silent: true), Is.True);
            Assert.That(inventory.TryEquip(mob, mob, pen, "pocket1", silent: true, force: true), Is.True);

            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack, storedCrowbar, out _, storageComp: SEntMan.GetComponent<StorageComponent>(backpack)), Is.True);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            SSpawnAtPosition("PuddleBlood", map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(mob, new DownedEvent());
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(jumpsuit), Is.GreaterThan(0f), "the jumpsuit must be soaked by crawling through blood");
            Assert.That(GetLevel(backpack), Is.GreaterThan(0f),
                "the backpack on the back must be soaked when the whole body lies in the puddle");
            Assert.That(GetLevel(belt), Is.GreaterThan(0f),
                "the belt must be soaked together with the rest of the carried gear");
            Assert.That(GetLevel(pen), Is.Zero,
                "an item in a pocket must stay clean");
            Assert.That(GetLevel(storedCrowbar), Is.Zero,
                "items inside a soiled backpack must stay clean");
        });
    }

    [Test]
    public async Task BagInDirtyPuddleDoesNotStainItsContents()
    {
        var map = await Pair.CreateTestMap();
        EntityUid backpack = default;
        EntityUid storedCrowbar = default;

        await Server.WaitPost(() =>
        {
            SSpawnAtPosition("PuddleBlood", map.GridCoords);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            storedCrowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(
                backpack, storedCrowbar, out _, storageComp: SEntMan.GetComponent<StorageComponent>(backpack)), Is.True);
        });

        await RunSeconds(3f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(backpack), Is.GreaterThan(0f),
                "a bag lying in a dirty puddle must get dirty itself");
            Assert.That(GetLevel(storedCrowbar), Is.Zero,
                "grime on the outside of a bag must not soak through to its contents");
        });
    }

    [Test]
    public async Task StandingInDirtyLiquidAddsMoreGrimeOverTime()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shoes = default;
        float initial = 0f;
        float later = 0f;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            shoes = SSpawnAtPosition("ClothingShoesColorBlack", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, shoes, "shoes", silent: true), Is.True);

            var puddle = SSpawnAtPosition("PuddleBlood", map.GridCoords);
            var step = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref step);
        });

        await Server.WaitAssertion(() =>
        {
            initial = GetLevel(shoes);
            Assert.That(initial, Is.GreaterThan(0f), "stepping into blood must stain the shoes");
            Assert.That(initial, Is.LessThan(ContaminationRules.PatchedThreshold),
                "one accidental step must not cover the shoes in blood");
        });

        await RunSeconds(3f);

        await Server.WaitAssertion(() =>
        {
            later = GetLevel(shoes);
            Assert.That(later, Is.GreaterThan(initial),
                "standing in the dirty puddle must keep adding grime over time");
            Assert.That(later, Is.LessThan(ContaminationRules.HeavyThreshold),
                "a few seconds in the puddle must still not cover the whole shoe");
        });
    }

    [Test]
    public async Task SingleHitDoesNotCoverTheVictimImmediately()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;
        EntityUid victimSuit = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
            victimSuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(victim, victim, victimSuit, "jumpsuit", silent: true), Is.True);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage, null);
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(knife), Is.GreaterThan(0f), "the knife must get bloodied");
            Assert.That(GetLevel(knife), Is.LessThan(ContaminationRules.HeavyThreshold));
            Assert.That(GetLevel(knife), Is.GreaterThan(GetLevel(victimSuit)),
                "the weapon must get dirtier than the victim's clothing from the same hit");
            Assert.That(GetLevel(victimSuit), Is.GreaterThan(0f), "the victim's jumpsuit must get bloodied");
            Assert.That(GetLevel(victimSuit), Is.LessThan(ContaminationRules.HeavyThreshold),
                "a single 10-damage hit must not cover the whole jumpsuit");
            Assert.That(GetLevel(attacker), Is.LessThan(ContaminationRules.HeavyThreshold),
                "a single hit must not cover the attacker either");
        });
    }

    [Test]
    public async Task AWeaponBecomesHeavilyBloodyInAFewHits()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
                var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage, null);
                SEntMan.EventBus.RaiseLocalEvent(knife, ev);
            }
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(knife), Is.GreaterThanOrEqualTo(ContaminationRules.HeavyThreshold),
                "a weapon used in a few real hits must end up heavily bloodied");
        });
    }

    [Test]
    public async Task AttackStainsTheVictimsBackpackAndBelt()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;
        EntityUid backpack = default;
        EntityUid belt = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            belt = SSpawnAtPosition("ClothingBeltUtility", map.GridCoords);

            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(victim, victim, backpack, "back", silent: true), Is.True);
            Assert.That(inventory.TryEquip(victim, victim, belt, "belt", silent: true), Is.True);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, knife, damage, null);
            SEntMan.EventBus.RaiseLocalEvent(knife, ev);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(backpack), Is.GreaterThan(0f),
                "a victim's backpack must get bloodied when they are attacked");
            Assert.That(GetLevel(belt), Is.GreaterThan(0f),
                "a victim's belt must get bloodied when they are attacked");
        });
    }

    [Test]
    public async Task AnchoredAtmosStructuresAreNotContaminated()
    {
        var map = await Pair.CreateTestMap();
        var fixtures = new List<EntityUid>();

        await Server.WaitPost(() =>
        {
            foreach (var prototype in new[]
                     {
                         "GasPipeStraight",
                         "GasPipeBend",
                         "GasVentPump",
                         "GasVentScrubber",
                         "GasPassiveVent",
                     })
            {
                fixtures.Add(SSpawnAtPosition(prototype, map.GridCoords));
            }
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var reactive = SEntMan.System<ReactiveSystem>();

            var contamination = SEntMan.System<SharedContaminationSystem>();

            foreach (var fixture in fixtures)
            {
                Assert.That(SEntMan.HasComponent<ItemComponent>(fixture), Is.True,
                    "station piping, vents and scrubbers carry ItemComponent and would otherwise match item staining");
                Assert.That(contamination.CanBeContaminated(fixture), Is.False,
                    $"{SEntMan.GetComponent<MetaDataComponent>(fixture).EntityName} must never be a contamination target");
                reactive.DoEntityReaction(fixture, new Solution("Blood", 20), ReactionMethod.Touch);
            }

            SSpawnAtPosition("PuddleBlood", map.GridCoords);
        });

        await RunSeconds(2f);

        await Server.WaitAssertion(() =>
        {
            foreach (var fixture in fixtures)
            {
                Assert.That(SEntMan.HasComponent<ContaminationComponent>(fixture), Is.False,
                    $"{SEntMan.GetComponent<MetaDataComponent>(fixture).EntityName} must not accumulate contamination");
            }
        });
    }

    private float GetLevel(EntityUid uid)
    {
        return SEntMan.TryGetComponent<ContaminationComponent>(uid, out var contamination)
            ? contamination.Level
            : 0f;
    }
}
