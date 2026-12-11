#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.StepTrigger.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Forensics.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Interaction.Events;
using Robust.Shared.Prototypes;
using Content.Shared.Inventory;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Contamination;

[TestFixture]
[NonParallelizable]
public sealed class ItemContaminationTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";
    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";
    private static readonly ProtoId<ReagentPrototype> JuiceReagent = "JuiceWatermelon";
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    private const string StainShader = "VGStain";
    private const string TestDna = "vanguard-test-dna";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task BloodSplashStainsWornClothing()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid suit = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            suit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, suit, "jumpsuit", silent: true), Is.True);

            SplashBlood(mob, 20);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(suit), Is.True,
                "clothing must pick up the stain of a blood splash on its wearer");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(suit).Level, Is.GreaterThan(0f));
        });
    }

    [Test]
    public async Task StainedItemCarriesReagentAndDnaEvidence()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
            SplashBlood(crowbar, 20, TestDna);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(crowbar);
            Assert.That(contamination.Reagents, Contains.Item(BloodReagent),
                "the stain must remember which reagent caused it");
            Assert.That(contamination.Dna, Contains.Item(TestDna),
                "the stain must remember the DNA that came with the blood");

            Assert.That(SEntMan.GetComponent<ForensicsComponent>(crowbar).DNAs, Contains.Item(TestDna),
                "the DNA must be visible to the existing forensic scanner");
        });
    }

    [Test]
    public async Task WashingRemovesStainAndItsEvidence()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
            SplashBlood(crowbar, 20, TestDna);
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedWashingSystem>().Wash(crowbar, 0f, 1f);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(crowbar);
            Assert.That(contamination.Level, Is.Zero, "washing must remove the stain");
            Assert.That(contamination.Dna, Is.Empty, "washing must forget the stain DNA");
            Assert.That(contamination.Reagents, Is.Empty, "washing must forget the stain reagents");

            Assert.That(SEntMan.GetComponent<ForensicsComponent>(crowbar).DNAs, Does.Not.Contain(TestDna),
                "washing must destroy the evidence that came from the stain");
        });
    }

    [Test]
    public async Task TouchingStainsTheToolAndTheHands()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var mobContamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination(
                (mob, mobContamination), 0.9f, Color.Red, BloodReagent);

            var ev = new ContactInteractionEvent(crowbar);
            SEntMan.EventBus.RaiseLocalEvent(mob, ev);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(crowbar), Is.True,
                "a dirty hand must leave a stain on the tool it touches");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(crowbar).Level, Is.GreaterThan(0f));
        });
    }

    [Test]
    public async Task StainedItemGetsStainShaderOnTheClient()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
            SplashBlood(crowbar, 20);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientCrowbar = ToClientUid(crowbar);
            Assert.That(CEntMan.TryGetComponent<SpriteComponent>(clientCrowbar, out var sprite), Is.True);

            var stained = sprite!.LayerData.Any(layer => layer.ShaderPrototype?.Id.StartsWith(StainShader) == true);
            Assert.That(stained, Is.True,
                "stained items must draw the stain shader over their own sprite instead of a tinted square");
        });
    }

    [Test]
    public async Task StainedClothingIsDrawnStainedOnTheWearer()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid suit = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            suit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, suit, "jumpsuit", silent: true), Is.True);

            SplashBlood(mob, 20);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientMob = ToClientUid(mob);
            Assert.That(CEntMan.TryGetComponent<SpriteComponent>(clientMob, out var sprite), Is.True);

            var stained = sprite!.LayerData.Any(layer => layer.ShaderPrototype?.Id.StartsWith(StainShader) == true);
            Assert.That(stained, Is.True,
                "worn clothing must be stained through the layer the wearer renders, not only on the item itself");
        });
    }

    [Test]
    public async Task StainedItemIsDrawnStainedInHand()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(crowbar);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination(
                (crowbar, contamination), 0.6f, Color.Red, BloodReagent);

            Assert.That(SEntMan.System<SharedHandsSystem>().TryForcePickupAnyHand(mob, crowbar), Is.True);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientMob = ToClientUid(mob);
            Assert.That(CEntMan.TryGetComponent<SpriteComponent>(clientMob, out var sprite), Is.True);

            var stained = sprite!.LayerData.Any(layer => layer.ShaderPrototype?.Id.StartsWith(StainShader) == true);
            Assert.That(stained, Is.True, "an item held in a hand must be drawn stained");
        });
    }

    [Test]
    public async Task ItemsLyingInBloodGetStained()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            SSpawnAtPosition("PuddleBlood", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
        });

        await RunSeconds(2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(crowbar), Is.True,
                "an item lying in a blood puddle must soak some of it up");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(crowbar).Level, Is.GreaterThan(0f));
        });
    }

    [Test]
    public async Task WashingRemovesTheStainShaderFromWornClothing()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            var suit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, suit, "jumpsuit", silent: true), Is.True);
            SplashBlood(mob, 20);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientMob = ToClientUid(mob);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientMob);
            Assert.That(sprite.LayerData.Any(layer => layer.ShaderPrototype?.Id == StainShader), Is.True,
                "the stain must be visible before washing");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedWashingSystem>().Wash(mob, 0f, 1f);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientMob = ToClientUid(mob);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientMob);
            Assert.That(sprite.LayerData.Any(layer => layer.ShaderPrototype?.Id == StainShader), Is.False,
                "washing must remove the stain shader without leaving artefacts");
        });
    }

    [Test]
    public async Task KnifeHitBloodiesWeaponGlovesAndClothing()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;
        EntityUid knife = default;
        EntityUid gloves = default;
        EntityUid victimSuit = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            knife = SSpawnAtPosition("CombatKnife", map.GridCoords);
            gloves = SSpawnAtPosition("ClothingHandsGlovesLatex", map.GridCoords);
            victimSuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);

            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(attacker, attacker, gloves, "gloves", silent: true), Is.True);
            Assert.That(inventory.TryEquip(victim, victim, victimSuit, "jumpsuit", silent: true), Is.True);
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
            Assert.That(GetLevel(knife), Is.GreaterThan(0f), "a knife that cut someone must be bloody");
            Assert.That(GetLevel(gloves), Is.GreaterThan(0f), "the attacker's gloves must be bloody");
            Assert.That(GetLevel(victimSuit), Is.GreaterThan(0f), "the victim's clothing must be bloody");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(attacker).HandLevel, Is.Zero,
                "gloves must keep the blood off the attacker's hands");
        });
    }

    [Test]
    public async Task BareHandsGetBloodyWhenHittingSomeone()
    {
        var map = await Pair.CreateTestMap();
        EntityUid attacker = default;
        EntityUid victim = default;

        await Server.WaitPost(() =>
        {
            attacker = SSpawnAtPosition("MobHuman", map.GridCoords);
            victim = SSpawnAtPosition("MobHuman", map.GridCoords);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var damage = new DamageSpecifier(SProtoMan.Index(SlashDamage), FixedPoint2.New(10));
            var ev = new MeleeHitEvent(new HashSet<EntityUid> { victim }, attacker, attacker, damage, null);
            SEntMan.EventBus.RaiseLocalEvent(attacker, ev);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(attacker).HandLevel, Is.GreaterThan(0f),
                "punching a bleeding person with bare hands must leave blood on them");
        });
    }

    [Test]
    public async Task PickingUpABloodyItemDoesNotCoatTheWholeBody()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);

            var contamination = SEntMan.EnsureComponent<ContaminationComponent>(crowbar);
            SEntMan.System<SharedContaminationSystem>().TryAddContamination(
                (crowbar, contamination), 0.8f, Color.Red, BloodReagent);
        });

        await RunTicksSync(2);

        // Picking up and dropping the same item ten times.
        for (var i = 0; i < 10; i++)
        {
            await Server.WaitPost(() =>
            {
                var ev = new ContactInteractionEvent(mob);
                SEntMan.EventBus.RaiseLocalEvent(crowbar, ev);
            });
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(mob).Level, Is.LessThan(0.35f),
                "touching a bloody item repeatedly must not cover the whole body in blood");
            Assert.That(GetLevel(crowbar), Is.LessThan(0.8f),
                "the grime must rub off the item as it is handled");
        });
    }

    [Test]
    public async Task SteppingIntoBloodOnlyDittiesTheShoes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shoes = default;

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
            Assert.That(GetLevel(shoes), Is.GreaterThan(0f), "walking through blood must dirty the shoes");
            Assert.That(GetLevel(mob), Is.Zero,
                "walking through blood must not dirty the whole body; taking the shoes off has to leave clean feet");
        });
    }

    [Test]
    public async Task WalkingBarefootStainsTheSoles()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            var puddle = SSpawnAtPosition("PuddleBlood", map.GridCoords);
            var step = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref step);
        });

        await Server.WaitAssertion(() =>
        {
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(contamination.FeetLevel, Is.GreaterThan(0f),
                "bare feet walking through blood must carry the stain on the soles");
        });
    }

    [Test]
    public async Task JuiceStainsKeepTheirOwnReagent()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shoes = default;
        EntityUid puddle = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            shoes = SSpawnAtPosition("ClothingShoesColorBlack", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, shoes, "shoes", silent: true), Is.True);

            puddle = SSpawnAtPosition("Puddle", map.GridCoords);
            var solution = new Solution();
            solution.AddReagent(JuiceReagent, FixedPoint2.New(30));
            Assert.That(SEntMan.System<PuddleSystem>().TryAddSolution(puddle, solution, sound: false), Is.True);

            var step = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref step);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<ContaminationComponent>(shoes, out var contamination), Is.True);
            Assert.That(contamination!.Reagents, Does.Contain(JuiceReagent),
                "juice on the shoes must stay juice, not turn into blood");
            Assert.That(contamination.Reagents, Does.Not.Contain(BloodReagent));
        });
    }

    [Test]
    public async Task WalkingInShoesLeavesTheFeetClean()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shoes = default;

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
            var contamination = SEntMan.GetComponent<ContaminationComponent>(mob);
            Assert.That(GetLevel(shoes), Is.GreaterThan(0f), "the shoes must get bloody");
            Assert.That(contamination.Level, Is.Zero, "the body must stay clean");
            Assert.That(contamination.FeetLevel, Is.Zero,
                "the soles must stay clean, so taking the shoes off leaves no barefoot tracks");
        });
    }

    [Test]
    public async Task CrawlingThroughBloodDittiesTheBody()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shoes = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            shoes = SSpawnAtPosition("ClothingShoesColorBlack", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, shoes, "shoes", silent: true), Is.True);

            Assert.That(SEntMan.System<StandingStateSystem>().Down(mob, force: true), Is.True,
                "the test mob must go prone");

            var puddle = SSpawnAtPosition("PuddleBlood", map.GridCoords);
            var step = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref step);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(mob), Is.GreaterThan(0f),
                "crawling through blood must dirty the whole body, not just the soles");
            Assert.That(GetLevel(shoes), Is.GreaterThan(0f), "the shoes must be bloody too");
        });
    }

    [Test]
    public async Task FallingIntoBloodPuddleStainsTheBody()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            SSpawnAtPosition("PuddleBlood", map.GridCoords);

            SEntMan.EventBus.RaiseLocalEvent(mob, new DownedEvent());
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(mob), Is.GreaterThan(0f),
                "falling over in a blood puddle must dirty the whole body");
            Assert.That(SEntMan.GetComponent<ContaminationComponent>(mob).HandLevel, Is.GreaterThan(0f),
                "falling into blood must also bloody the hands");
        });
    }

    [Test]
    public async Task WalkingThroughBloodStainsTheShoes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid shoes = default;
        EntityUid puddle = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            shoes = SSpawnAtPosition("ClothingShoesColorBlack", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, mob, shoes, "shoes", silent: true), Is.True);

            puddle = SSpawnAtPosition("PuddleBlood", map.GridCoords);
            var step = new StepTriggeredOnEvent(puddle, mob);
            SEntMan.EventBus.RaiseLocalEvent(puddle, ref step);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(shoes), Is.GreaterThan(0f), "walking through blood must stain the shoes");
        });
    }

    private float GetLevel(EntityUid uid)
    {
        return SEntMan.TryGetComponent<ContaminationComponent>(uid, out var contamination)
            ? contamination.Level
            : 0f;
    }

    [Test]
    public async Task SplashStainsTheSameSlotsAsTheReference()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid backpack = default;
        EntityUid belt = default;
        EntityUid mask = default;
        EntityUid glasses = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            belt = SSpawnAtPosition("ClothingBeltUtility", map.GridCoords);
            mask = SSpawnAtPosition("ClothingMaskGas", map.GridCoords);
            glasses = SSpawnAtPosition("ClothingEyesGlassesSunglasses", map.GridCoords);

            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(mob, mob, backpack, "back", silent: true), Is.True);
            Assert.That(inventory.TryEquip(mob, mob, belt, "belt", silent: true), Is.True);
            Assert.That(inventory.TryEquip(mob, mob, mask, "mask", silent: true), Is.True);
            Assert.That(inventory.TryEquip(mob, mob, glasses, "eyes", silent: true), Is.True);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var reactive = SEntMan.System<ReactiveSystem>();
            reactive.DoEntityReaction(mob, new Solution("Blood", 10), ReactionMethod.Touch);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetLevel(mask), Is.GreaterThan(0f), "a mask is stained in the reference");
            Assert.That(GetLevel(glasses), Is.GreaterThan(0f), "glasses are stained in the reference");
            Assert.That(GetLevel(backpack), Is.Zero,
                "the reference only bloodies outer clothing, uniform, mask, head and glasses, not backpacks");
            Assert.That(GetLevel(belt), Is.Zero, "the reference does not bloody belts");
        });
    }

    [Test]
    public async Task OuterClothingReducesStainsOnClothingUnderneath()
    {
        var map = await Pair.CreateTestMap();
        EntityUid bare = default;
        EntityUid coated = default;
        EntityUid suited = default;
        EntityUid bareSuit = default;
        EntityUid coatSuit = default;
        EntityUid hardsuitSuit = default;

        await Server.WaitPost(() =>
        {
            bare = SSpawnAtPosition("MobHuman", map.GridCoords);
            coated = SSpawnAtPosition("MobHuman", map.GridCoords);
            suited = SSpawnAtPosition("MobHuman", map.GridCoords);

            bareSuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            coatSuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            hardsuitSuit = SSpawnAtPosition("ClothingUniformJumpsuitCargo", map.GridCoords);
            var coat = SSpawnAtPosition("ClothingOuterCoatLab", map.GridCoords);
            var hardsuit = SSpawnAtPosition("ClothingOuterHardsuitEVA", map.GridCoords);

            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(bare, bare, bareSuit, "jumpsuit", silent: true), Is.True);
            Assert.That(inventory.TryEquip(coated, coated, coatSuit, "jumpsuit", silent: true), Is.True);
            Assert.That(inventory.TryEquip(suited, suited, hardsuitSuit, "jumpsuit", silent: true), Is.True);
            Assert.That(inventory.TryEquip(coated, coated, coat, "outerClothing", silent: true), Is.True);
            Assert.That(inventory.TryEquip(suited, suited, hardsuit, "outerClothing", silent: true), Is.True);
        });

        await RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            var reactive = SEntMan.System<ReactiveSystem>();
            foreach (var mob in new[] { bare, coated, suited })
                reactive.DoEntityReaction(mob, new Solution("Blood", 10), ReactionMethod.Touch);
        });

        await Server.WaitAssertion(() =>
        {
            var bareLevel = GetLevel(bareSuit);
            var coatedLevel = GetLevel(coatSuit);
            var suitedLevel = GetLevel(hardsuitSuit);

            Assert.That(bareLevel, Is.GreaterThan(0f), "a jumpsuit without outer clothing must get stained");
            Assert.That(coatedLevel, Is.GreaterThan(0f), "a jacket still lets some blood through");
            Assert.That(coatedLevel, Is.LessThan(bareLevel), "a jacket must reduce stains on the jumpsuit underneath");
            Assert.That(suitedLevel, Is.Zero, "a full suit must keep the jumpsuit underneath clean");
        });
    }

    [Test]
    public async Task WaterPuddleDoesNotStainItems()
    {
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
            var water = new Solution();
            water.AddReagent(WaterReagent, FixedPoint2.New(20));
            SEntMan.System<ReactiveSystem>().DoEntityReaction(crowbar, water, ReactionMethod.Touch);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ContaminationComponent>(crowbar), Is.False,
                "clean water must not add a stain");
        });
    }

    private void SplashBlood(EntityUid target, int amount, string? dna = null)
    {
        var solution = new Solution();

        if (dna == null)
        {
            solution.AddReagent(BloodReagent, FixedPoint2.New(amount));
        }
        else
        {
            var id = new ReagentId(BloodReagent, [new DnaData { DNA = dna }]);
            solution.AddReagent(id, FixedPoint2.New(amount));
        }

        SEntMan.System<ReactiveSystem>().DoEntityReaction(target, solution, ReactionMethod.Touch);
    }
}
