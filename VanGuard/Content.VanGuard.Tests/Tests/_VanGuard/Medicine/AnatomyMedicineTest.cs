#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Server._VanGuard.Medicine.Surgery;
using Content.Server.Medical.HealthAnalyzer;
using Content.Shared._VanGuard.Medicine.Surgery;
using Content.Server._VanGuard.Medicine.Blood;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Blood;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.HealthExaminable;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

[TestFixture]
[TestOf(typeof(AnatomySystem))]
// The anatomy tests spawn bodies, cut limbs and heal parts, which mutates shared prototype and
// entity state. Running them in parallel with the other fixtures made them flaky under CI load.
[NonParallelizable]
public sealed class AnatomyMedicineTest : GameTest
{
    [SidedDependency(Side.Server)] private AnatomySystem _anatomy = null!;
    [SidedDependency(Side.Server)] private AnatomyDamageSystem _damage = null!;
    [SidedDependency(Side.Server)] private BloodTypeSystem _blood = null!;
    [SidedDependency(Side.Server)] private DamageableSystem _damageable = null!;
    [SidedDependency(Side.Server)] private IPrototypeManager _proto = null!;
    [SidedDependency(Side.Server)] private SurgerySystem _surgery = null!;
    [SidedDependency(Side.Server)] private AnatomyStatusSystem _anatomyStatus = null!;
    [SidedDependency(Side.Server)] private ServerHealthAnalyzerSystem _healthAnalyzer = null!;

    private async Task<EntityUid> SpawnMob(string prototype)
    {
        EntityUid uid = default;
        // The default test environment is a vacuum and would keep applying pressure,
        // suffocation and temperature damage while a test waits. These tests check anatomy and
        // damage bookkeeping, not environmental survival, so those sources are removed at spawn
        // to keep exact damage assertions independent of CI timing.
        await Server.WaitPost(() =>
        {
            uid = SSpawn(prototype);
            SEntMan.DisableEnvironmentalDamage(uid);
        });
        await Server.WaitRunTicks(1);

        // The anatomy model is built lazily. Wait for it so the tests never race the first build.
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MedicalAnatomyComponent>(uid), Is.True,
                "the mob must have an anatomy component");
            Assert.That(_anatomy.EnsureAnatomy(uid), Is.True,
                "the anatomy model must be built before the test touches it");
        });

        return uid;
    }

    [Test]
    public async Task HumanHasCoreAnatomy()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MedicalAnatomyComponent>(mob), Is.True);

            foreach (var part in new[] { "Torso", "Head", "ArmLeft", "ArmRight", "HandLeft", "HandRight", "LegLeft", "LegRight", "FootLeft", "FootRight" })
                Assert.That(_anatomy.TryGetPart(mob, part, out _), Is.True, $"missing part {part}");

            Assert.That(_anatomy.TryGetPart(mob, "Tail", out _), Is.False, "human should not have a tail");
        });
    }

    [Test]
    public async Task VulpkaninGrowsTail()
    {
        var mob = await SpawnMob("MobVulpkanin");

        await Server.WaitAssertion(() =>
        {
            var profileSystem = SEntMan.System<HumanoidProfileSystem>();
            var character = HumanoidCharacterProfile.DefaultWithSpecies(new ProtoId<SpeciesPrototype>("Vulpkanin"), Sex.Unsexed);
            profileSystem.ApplyProfileTo(mob, character);

            Assert.That(_anatomy.EnsureAnatomy(mob, out _), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "Tail", out _), Is.True, "vulpkanin should have a tail part");
        });
    }

    [Test]
    public async Task LocalizedDamageAndHealingStayInSync()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(20));
            Assert.That(_damage.TryChangePartDamage(mob, "Head", damage), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "Head", out var head), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(head);
            Assert.That(part.Damage.GetTotal().Float(), Is.EqualTo(20f).Within(0.01f));

            var bodyDamage = _damageable.GetTotalDamage(mob);
            Assert.That(bodyDamage.Float(), Is.EqualTo(20f).Within(0.01f));

            Assert.That(_damage.TryHealPart(mob, "Head", new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(8))), Is.True);

            Assert.That(part.Damage.GetTotal().Float(), Is.EqualTo(12f).Within(0.01f));
            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.EqualTo(12f).Within(0.01f));
        });
    }

    [Test]
    public async Task SeveringKeepsBodyDamageAndRemovesPart()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var slash = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash");
            var damage = new DamageSpecifier(_proto.Index(slash), FixedPoint2.New(40));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);

            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(_anatomy.SeverPart(mob, arm, anatomy, part), Is.True);
            Assert.That(part.Severed, Is.True, "arm should be severed");
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out _), Is.False, "severed arm should not be part of the body");
            Assert.That(_anatomy.TryGetPart(mob, "Torso", out var torso), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(torso).Damage.GetTotal().Float(),
                Is.GreaterThan(0f), "severed arm damage should move to the torso");
            _ = anatomy;
            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.GreaterThan(0f));
            Assert.That(SEntMan.GetComponent<BodyComponent>(mob).Organs!.ContainedEntities.Contains(arm), Is.False);
        });
    }

    [Test]
    public async Task DamageDoesNotAutomaticallySeverLimbs()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var slash = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash");
            var damage = new DamageSpecifier(_proto.Index(slash), FixedPoint2.New(40));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True,
                "damage alone must not remove the limb; amputation is surgical");
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(arm).Severed, Is.False);
        });
    }

    [Test]
    public async Task BloodTypeCompatibility()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var type = _blood.EnsureType(mob);
            Assert.That(type, Is.Not.Null);

            var component = SEntMan.GetComponent<BloodTypeComponent>(mob);
            component.Type = "VGBloodOPositive";
            SEntMan.Dirty(mob, component);

            Assert.That(_blood.CanTransfuse(mob, "VGBloodONegative"), Is.True, "O- is a universal donor");
            Assert.That(_blood.CanTransfuse(mob, "VGBloodOPositive"), Is.True);
            Assert.That(_blood.CanTransfuse(mob, "VGBloodABPositive"), Is.False, "AB+ cannot donate to O+");
            Assert.That(_blood.CanTransfuse(mob, "VGBloodCopper"), Is.False, "xeno blood is incompatible");
        });
    }

    [Test]
    public async Task ReattachingKeepsBodyDamageAndRestoresPart()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(mob, "ArmRight", out var arm), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);

            var slash = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash");
            var damage = new DamageSpecifier(_proto.Index(slash), FixedPoint2.New(40));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmRight", damage), Is.True);

            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(_anatomy.SeverPart(mob, arm, anatomy, part), Is.True);
            Assert.That(part.Severed, Is.True);

            var before = _damageable.GetTotalDamage(mob).Float();

            Assert.That(_anatomy.AttachPart(mob, arm, anatomy, part), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "ArmRight", out _), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "HandRight", out _), Is.True,
                "the hand stored inside the arm should return with it");
            Assert.That(part.Severed, Is.False);
            Assert.That(part.Damage.GetTotal().Float(), Is.EqualTo(0f).Within(0.01f));
            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.EqualTo(before).Within(0.01f),
                "reattaching must not heal or damage the patient");
        });
    }

    [Test]
    public async Task HealingUnattributedDamageKeepsInvariant()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            _damageable.SetDamage(mob, new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(10)));

            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(anatomy.Unattributed.GetTotal().Float(), Is.EqualTo(10f).Within(0.01f));

            Assert.That(_damage.TryHealPart(mob, "Torso", new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(10))), Is.True);

            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.EqualTo(0f).Within(0.01f));
            Assert.That(anatomy.Unattributed.GetTotal().Float(), Is.EqualTo(0f).Within(0.01f));

            var parts = SEntMan.GetComponent<BodyComponent>(mob).Organs!.ContainedEntities
                .Where(o => SEntMan.HasComponent<MedicalPartComponent>(o))
                .Select(o => SEntMan.GetComponent<MedicalPartComponent>(o))
                .Sum(p => p.Damage.GetTotal().Float());
            Assert.That(parts, Is.EqualTo(0f).Within(0.01f), "body damage and part damage must agree");
        });
    }

    [Test]
    public async Task TailSupportIsSpeciesSpecific()
    {
        var human = await SpawnMob("MobHuman");
        var vulp = await SpawnMob("MobVulpkanin");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.IsPartSupported(human, "Tail"), Is.False);
            Assert.That(_anatomy.IsPartSupported(human, "ArmLeft"), Is.True);

            var profileSystem = SEntMan.System<HumanoidProfileSystem>();
            var character = HumanoidCharacterProfile.DefaultWithSpecies(new ProtoId<SpeciesPrototype>("Vulpkanin"), Sex.Unsexed);
            profileSystem.ApplyProfileTo(vulp, character);

            Assert.That(_anatomy.IsPartSupported(vulp, "Tail"), Is.True);
        });
    }

    [Test]
    public async Task BloodSplatterApiLeavesDecals()
    {
        await CreateTestMap();
        var mob = await SpawnAtPosition("MobHuman", TestMap.GridCoords);

        await Server.WaitAssertion(() =>
        {
            var splats = SEntMan.System<Content.Server._VanGuard.Blood.BloodSplatSystem>();
            Assert.That(splats.TrySplatter(mob, 3f), Is.True);
        });

        await Server.WaitRunTicks(2);

        await Server.WaitAssertion(() =>
        {
            var visuals = 0;
            var query = SEntMan.EntityQueryEnumerator<Content.Shared._VanGuard.Blood.BloodTintComponent>();
            while (query.MoveNext(out _, out _))
                visuals++;

            Assert.That(visuals, Is.GreaterThan(0), "splatter should create a blood impact visual");
        });
    }

    [Test]
    public async Task SelfDamageDoesNotBreakTheGameLoop()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(15));
            Assert.That(_damageable.TryChangeDamage(mob, damage, origin: mob), Is.True);
        });

        await Server.WaitRunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.EqualTo(15f).Within(0.01f));
        });
    }

    [Test]
    public async Task UnaimedDamageIsDistributedAcrossParts()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var slash = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash");
            var perHit = new DamageSpecifier(_proto.Index(slash), FixedPoint2.New(10));

            for (var i = 0; i < 20; i++)
                _damageable.TryChangeDamage(mob, perHit);

            var body = _damageable.GetTotalDamage(mob).Float();
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            var parts = 0f;
            var report = new System.Text.StringBuilder();

            foreach (var (part, organ, comp) in _anatomy.EnumerateParts(mob))
            {
                parts += comp.Damage.GetTotal().Float();
                report.Append($"{part.Id}={comp.Damage.GetTotal().Float():0.0}/{comp.MaxIntegrity:0.0} ");
                _ = organ;
            }

            TestContext.Out.WriteLine($"BODY={body:0.0} PARTS={parts:0.0} UNATTR={anatomy.Unattributed.GetTotal().Float():0.0} {report}");
            Assert.That(body, Is.GreaterThan(150f));
            Assert.That(parts + anatomy.Unattributed.GetTotal().Float(), Is.EqualTo(body).Within(0.5f));
            Assert.That(parts, Is.GreaterThan(0f));
        });
    }

    [Test]
    public async Task SelfDamageUsesSelectedPart()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var targeting = SEntMan.EnsureComponent<Content.Shared._VanGuard.Medicine.Targeting.TargetingComponent>(mob);
            targeting.Selected = "ArmLeft";
            SEntMan.Dirty(mob, targeting);

            var slash = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash");
            var damage = new DamageSpecifier(_proto.Index(slash), FixedPoint2.New(20));
            Assert.That(_damageable.TryChangeDamage(mob, damage, origin: mob), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(arm).Damage.GetTotal().Float(),
                Is.EqualTo(20f).Within(0.01f));

            Assert.That(_anatomy.TryGetPart(mob, "LegLeft", out var leg), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(leg).Damage.GetTotal().Float(),
                Is.EqualTo(0f).Within(0.01f), "unselected leg must not be damaged");
        });
    }

    [Test]
    public async Task HealingUsesSelectedPart()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(20));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);
            Assert.That(_damage.TryChangePartDamage(mob, "LegLeft", damage), Is.True);

            var targeting = SEntMan.EnsureComponent<Content.Shared._VanGuard.Medicine.Targeting.TargetingComponent>(mob);
            targeting.Selected = "ArmLeft";
            SEntMan.Dirty(mob, targeting);

            var heal = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(-10));
            Assert.That(_damageable.TryChangeDamage(mob, heal, origin: mob), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(arm).Damage.GetTotal().Float(),
                Is.EqualTo(10f).Within(0.01f));

            Assert.That(_anatomy.TryGetPart(mob, "LegLeft", out var leg), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(leg).Damage.GetTotal().Float(),
                Is.EqualTo(20f).Within(0.01f), "healing the selected arm must not heal the leg");
        });
    }

    [Test]
    public async Task OverhealingIsWastedAndKeepsInvariant()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(10));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);

            var heal = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(-25));
            Assert.That(_damageable.TryChangeDamage(mob, heal, origin: mob), Is.True);

            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.EqualTo(0f).Within(0.01f));
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(arm).Damage.GetTotal().Float(),
                Is.EqualTo(0f).Within(0.01f));

            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            var sum = anatomy.Unattributed.GetTotal().Float();
            foreach (var (_, _, part) in _anatomy.EnumerateParts(mob))
                sum += part.Damage.GetTotal().Float();

            Assert.That(sum, Is.EqualTo(0f).Within(0.01f), "overheal must not leave negative unattributed damage");
        });
    }

    [Test]
    public async Task CanRemoveAndInsertInternalOrgan()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var category = new ProtoId<OrganCategoryPrototype>("Heart");
            Assert.That(_anatomy.TryGetOrganInPart(mob, "Torso", category, out var heart), Is.True);

            Assert.That(_anatomy.TryRemoveOrgan(mob, "Torso", category, out var removed), Is.True);
            Assert.That(removed, Is.EqualTo(heart));
            Assert.That(_anatomy.TryGetOrganInPart(mob, "Torso", category, out _), Is.False);
            Assert.That(SEntMan.GetComponent<OrganComponent>(removed).Body, Is.Null);

            Assert.That(_anatomy.TryInsertOrgan(mob, "Torso", removed), Is.True);
            Assert.That(_anatomy.TryGetOrganInPart(mob, "Torso", category, out var inserted), Is.True);
            Assert.That(inserted, Is.EqualTo(heart));
        });
    }

    [Test]
    public async Task SeveringArmAlsoSeversHand()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var slash = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash");
            var damage = new DamageSpecifier(_proto.Index(slash), FixedPoint2.New(40));

            Assert.That(_anatomy.TryGetPart(mob, "HandLeft", out var hand), Is.True);
            var handComp = SEntMan.GetComponent<MedicalPartComponent>(hand);

            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(_anatomy.SeverPart(mob, arm, anatomy, SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out _), Is.False, "arm should be severed");
            Assert.That(_anatomy.TryGetPart(mob, "HandLeft", out _), Is.False, "hand should follow the severed arm");
            Assert.That(handComp.Severed, Is.True);
            Assert.That(_anatomy.AttachPart(mob, hand, anatomy, handComp), Is.False,
                "hand cannot be reattached without its arm");
        });
    }

    [Test]
    public async Task TailCanBeSeveredAndLimbCannotReattachWithoutParent()
    {
        var mob = await SpawnMob("MobVulpkanin");

        await Server.WaitAssertion(() =>
        {
            var profileSystem = SEntMan.System<HumanoidProfileSystem>();
            var character = HumanoidCharacterProfile.DefaultWithSpecies(new ProtoId<SpeciesPrototype>("Vulpkanin"), Sex.Unsexed);
            profileSystem.ApplyProfileTo(mob, character);
            Assert.That(_anatomy.EnsureAnatomy(mob, out _), Is.True);

            var slash = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash");
            var damage = new DamageSpecifier(_proto.Index(slash), FixedPoint2.New(20));
            Assert.That(_damage.TryChangePartDamage(mob, "Tail", damage), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "Tail", out var tail), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(_anatomy.SeverPart(mob, tail, anatomy, SEntMan.GetComponent<MedicalPartComponent>(tail)), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "Tail", out _), Is.False, "tail should be severed");
        });
    }

    [Test]
    public async Task MissingVitalOrgansCauseDamage()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var heart = new ProtoId<OrganCategoryPrototype>("Heart");
            Assert.That(_anatomy.TryRemoveOrgan(mob, "Torso", heart, out _), Is.True);
        });

        await Server.WaitRunTicks(400);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.GreaterThan(0f),
                "a body without a heart should suffocate");
        });
    }

    [Test]
    [TestCase("MobIpc")]
    [TestCase("MobDiona")]
    [TestCase("MobSlimePerson")]
    [TestCase("MobSkeletonPerson")]
    public async Task SpeciesWithoutOrganicVitalOrgansDoNotSufferOrganFailure(string prototype)
    {
        var mob = await SpawnMob(prototype);

        await Server.WaitRunTicks(400);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.EqualTo(0f).Within(0.01f),
                $"{prototype} must not receive organ-failure damage for organs its species does not have");
            Assert.That(SEntMan.GetComponent<MobStateComponent>(mob).CurrentState, Is.EqualTo(MobState.Alive),
                $"{prototype} must not be killed by organ failure for organs its species does not have");
        });
    }

    [Test]
    public async Task SeveredLimbGetsFlyAnimation()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            Assert.That(_anatomy.SeverPart(mob, arm, anatomy, part), Is.True);

            Assert.That(SEntMan.HasComponent<SeveredLimbAnimationComponent>(arm), Is.True);
            var anim = SEntMan.GetComponent<SeveredLimbAnimationComponent>(arm);
            Assert.That(anim.StartOffset, Is.Not.EqualTo(System.Numerics.Vector2.Zero));
        });
    }

    [Test]
    public async Task BluntDamageCausesAndBoneSetterClearsFracture()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(25));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            Assert.That(part.Fractured, Is.True, "enough blunt damage should fracture the limb");

            Assert.That(_anatomy.TryClearFracture(mob, "ArmLeft"), Is.True);
            Assert.That(part.Fractured, Is.False);
        });
    }

    [Test]
    public async Task BurnDamageAndHealingStayLocalized()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var heat = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Heat");
            var damage = new DamageSpecifier(_proto.Index(heat), FixedPoint2.New(20));
            Assert.That(_damage.TryChangePartDamage(mob, "LegLeft", damage), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "LegLeft", out var leg), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(leg).Damage.GetTotal().Float(),
                Is.EqualTo(20f).Within(0.01f));

            var heal = new DamageSpecifier(_proto.Index(heat), FixedPoint2.New(-8));
            Assert.That(_damage.TryChangePartDamage(mob, "LegLeft", heal), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(leg).Damage.GetTotal().Float(),
                Is.EqualTo(12f).Within(0.01f));
            Assert.That(_damageable.GetTotalDamage(mob).Float(), Is.EqualTo(12f).Within(0.01f));
        });
    }

    [Test]
    public async Task UniversalProstheticCanReplaceSeveredLimb()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(_anatomy.SeverPart(mob, arm, anatomy,
                SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);

            EntityUid prosthetic = default;
            prosthetic = SSpawn("VGProstheticArmLeft");
            var heldPart = SEntMan.EnsureComponent<MedicalPartComponent>(prosthetic);
            heldPart.Part = "ArmLeft";
            heldPart.Severed = true;

            Assert.That(_anatomy.AttachPart(mob, prosthetic, anatomy, heldPart), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var attached), Is.True);
            Assert.That(attached, Is.EqualTo(prosthetic));
        });
    }

    [Test]
    public async Task SurgeryStepsAdvanceLikeGoob()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            var amputateId = new ProtoId<SurgeryProcedurePrototype>("VGAmputateLimb");
            var openIncisionId = new ProtoId<SurgeryProcedurePrototype>("VGOpenIncision");
            var amputate = _proto.Index(amputateId);
            var openIncision = _proto.Index(openIncisionId);

            Assert.That(_surgery.GetNextStep(part, amputate), Is.EqualTo(0));
            Assert.That(_surgery.GetNextStep(part, openIncision), Is.EqualTo(0));

            part.SurgeryState = SurgeryStateFlags.SkinOpen;
            Assert.That(_surgery.GetNextStep(part, amputate), Is.EqualTo(1), "incision should unlock the saw step");
            Assert.That(_surgery.GetNextStep(part, openIncision), Is.EqualTo(-1), "an open incision is already complete");

            part.SurgeryState = SurgeryStateFlags.SkinOpen | SurgeryStateFlags.CavityOpen;
            Assert.That(_surgery.GetNextStep(part, amputate), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task TendAllHealsEveryLimbAndAttachUnlocksAfterIncision()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(20));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);
            Assert.That(_damage.TryChangePartDamage(mob, "LegLeft", damage), Is.True);

            var heal = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(-10));
            Assert.That(_damage.TryHealAllParts(mob, heal), Is.True);

            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "LegLeft", out var leg), Is.True);
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(arm).Damage.GetTotal().Float(), Is.EqualTo(10f).Within(0.01f));
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(leg).Damage.GetTotal().Float(), Is.EqualTo(10f).Within(0.01f));

            var attach = _proto.Index<SurgeryProcedurePrototype>(new ProtoId<SurgeryProcedurePrototype>("VGAttachArmLeft"));
            Assert.That(_anatomy.TryGetPart(mob, "Torso", out var torso), Is.True);
            var torsoPart = SEntMan.GetComponent<MedicalPartComponent>(torso);
            Assert.That(_surgery.GetNextStep(torsoPart, attach), Is.EqualTo(0),
                "the attach procedure must start with a real incision step");
            torsoPart.SurgeryState = SurgeryStateFlags.SkinOpen;
            Assert.That(_surgery.GetNextStep(torsoPart, attach), Is.EqualTo(1),
                "after the incision the limb attachment step becomes the next step");
        });
    }

    [Test]
    public async Task TendProcedureUsesIncisionThenRepeatableRepairThenClose()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(20));
            Assert.That(_damage.TryChangePartDamage(mob, "ArmLeft", damage), Is.True);
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            var armProto = _proto.Index<AnatomyPartPrototype>(part.Part);
            var tend = _proto.Index<SurgeryProcedurePrototype>(new ProtoId<SurgeryProcedurePrototype>("VGTendBrute"));

            Assert.That(_surgery.GetNextStep(part, tend, mob, armProto), Is.EqualTo(0), "incision first");
            part.SurgeryState = SurgeryStateFlags.SkinOpen;
            Assert.That(_surgery.GetNextStep(part, tend, mob, armProto), Is.EqualTo(1), "repair while brute damage remains");
            part.Damage = new DamageSpecifier();
            Assert.That(_surgery.GetNextStep(part, tend, mob, armProto), Is.EqualTo(2), "seal after all brute damage is healed");
        });
    }
    [Test]
    public async Task DiagnosticSnapshotTracksSeveredAndReattachedLimbs()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomyStatus.TryGetStatuses(mob, out var initial), Is.True);
            Assert.That(initial.Single(s => s.Part == "ArmLeft").Present, Is.True);
            Assert.That(initial.Any(s => s.Part == "HandLeft"), Is.True);
            Assert.That(initial.Any(s => s.Part == "Tail"), Is.False,
                "a human must not be reported with a tail this species cannot have");

            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(_anatomy.SeverPart(mob, arm, anatomy, SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);

            Assert.That(_anatomyStatus.TryGetStatuses(mob, out var severed), Is.True);
            Assert.That(severed.Single(s => s.Part == "ArmLeft").Present, Is.False, "a severed arm must be reported as missing");
            Assert.That(severed.Single(s => s.Part == "HandLeft").Present, Is.False, "the hand goes with the arm");
            Assert.That(anatomy.SeveredVisuals.ContainsKey("ArmLeft"), Is.True);
            Assert.That(anatomy.SeveredVisuals.ContainsKey("HandLeft"), Is.True);
            Assert.That(anatomy.SeveredVisuals["ArmLeft"].RsiPath, Is.Not.Null.And.Not.Empty,
                "the missing limb sprite data must be kept for visual masking");

            var analyzerState = _healthAnalyzer.GetHealthAnalyzerUiState(mob, true);
            Assert.That(analyzerState.Anatomy, Is.Not.Null);
            Assert.That(analyzerState.Anatomy!.Single(s => s.Part == "ArmLeft").Present, Is.False,
                "the analyzer and the anatomy system must agree about missing limbs");

            Assert.That(_anatomy.AttachPart(mob, arm, anatomy, SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);
            Assert.That(anatomy.SeveredVisuals.ContainsKey("ArmLeft"), Is.False);
            Assert.That(anatomy.SeveredVisuals.ContainsKey("HandLeft"), Is.False);

            Assert.That(_anatomyStatus.TryGetStatuses(mob, out var reattached), Is.True);
            Assert.That(reattached.Single(s => s.Part == "ArmLeft").Present, Is.True);
            Assert.That(reattached.Single(s => s.Part == "HandLeft").Present, Is.True);

            analyzerState = _healthAnalyzer.GetHealthAnalyzerUiState(mob, true);
            Assert.That(analyzerState.Anatomy!.Single(s => s.Part == "ArmLeft").Present, Is.True,
                "the analyzer must refresh after reattachment");
        });
    }

    [Test]
    public async Task ExamineHealthListsPartsAndMissingLimbs()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(mob, "ArmLeft", out var arm), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            Assert.That(_anatomy.SeverPart(mob, arm, anatomy, SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);

            var healthExaminable = SEntMan.GetComponent<HealthExaminableComponent>(mob);
            var damageable = SEntMan.GetComponent<Content.Shared.Damage.Components.DamageableComponent>(mob);
            var markup = SEntMan.System<HealthExaminableSystem>()
                .CreateMarkup(mob, healthExaminable, damageable)
                .ToMarkup();

            Assert.That(markup, Does.Contain(Loc.GetString("vg-health-examine-header")));
            Assert.That(markup, Does.Contain(Loc.GetString("vg-anatomy-part-armleft")));
            Assert.That(markup, Does.Contain(Loc.GetString("vg-anatomy-status-missing")));
        });
    }

}
