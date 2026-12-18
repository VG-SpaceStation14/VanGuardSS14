#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Medical.Healing;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Exercises the real healing interaction so bandage local-bleeding selection is validated
///     against the patient, not the healer's own aiming selection.
/// </summary>
[TestFixture]
[TestOf(typeof(BandageSystem))]
public sealed class BandageTargetingTest : GameTest
{
    [SidedDependency(Side.Server)] private AnatomySystem _anatomy = null!;
    [SidedDependency(Side.Server)] private AnatomyDamageSystem _damage = null!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private IPrototypeManager _proto = null!;

    private async Task EnsureMob(EntityUid mob)
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.DisableEnvironmentalDamage(mob);
            Assert.That(_anatomy.EnsureAnatomy(mob, out _), Is.True);
        });
    }

    private void SelectPart(EntityUid body, string? part)
    {
        var targeting = SEntMan.EnsureComponent<TargetingComponent>(body);
        targeting.Selected = part;
        targeting.Body = part == null ? null : SEntMan.GetNetEntity(body);
        SEntMan.Dirty(body, targeting);
    }

    private void SetBleeding(EntityUid body, string partId, float rate)
    {
        Assert.That(_anatomy.TryGetPart(body, partId, out var organ), Is.True, $"missing part {partId}");
        var part = SEntMan.GetComponent<MedicalPartComponent>(organ);
        part.BleedRate = rate;
        part.BleedSuppressed = false;
        SEntMan.Dirty(organ, part);

        var stream = SEntMan.GetComponent<BloodstreamComponent>(body);
        SEntMan.System<BloodstreamSystem>().TryModifyBleedAmount((body, stream), rate);
    }

    private bool IsBleedSuppressed(EntityUid body, string partId)
    {
        Assert.That(_anatomy.TryGetPart(body, partId, out var organ), Is.True, $"missing part {partId}");
        return SEntMan.GetComponent<MedicalPartComponent>(organ).BleedSuppressed;
    }

    private async Task UseBandage(EntityUid healer, EntityUid patient)
    {
        var bandage = await SpawnAtPosition("Gauze", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(healer, bandage, checkActionBlocker: false), Is.True);
            var ev = new AfterInteractEvent(healer, bandage, patient,
                SEntMan.GetComponent<TransformComponent>(patient).Coordinates, canReach: true);
            SEntMan.EventBus.RaiseLocalEvent(bandage, ev);
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(healer), Is.True,
                "the bandage interaction must start a real healing do-after");
        });

        await Server.WaitRunTicks(130); // > 3 second Gauze delay at 30 Hz
    }

    [Test]
    public async Task SelfTreatmentUsesOwnSelectedPart()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        await EnsureMob(patient);

        await Server.WaitAssertion(() =>
        {
            SetBleeding(patient, "ArmLeft", 5f);
            SetBleeding(patient, "ArmRight", 5f);
            SelectPart(patient, "ArmLeft");
        });

        await UseBandage(patient, patient);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBleedSuppressed(patient, "ArmLeft"), Is.True);
            Assert.That(IsBleedSuppressed(patient, "ArmRight"), Is.False);
        });
    }

    [Test]
    public async Task TreatingAnotherUsesPatientSelectionNotHealers()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var healer = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        await EnsureMob(patient);
        await EnsureMob(healer);

        await Server.WaitAssertion(() =>
        {
            SetBleeding(patient, "ArmLeft", 5f);
            SetBleeding(patient, "ArmRight", 5f);
            SetBleeding(healer, "ArmLeft", 5f);
            SetBleeding(healer, "ArmRight", 5f);

            // The patient's requested zone is authoritative. The healer's aim must not redirect it.
            SelectPart(patient, "ArmLeft");
            SelectPart(healer, "ArmRight");
        });

        await UseBandage(healer, patient);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBleedSuppressed(patient, "ArmLeft"), Is.True,
                "the patient's selected arm must be the local treatment target");
            Assert.That(IsBleedSuppressed(patient, "ArmRight"), Is.False,
                "the healer's aim must not be used as the patient's treatment target");
            Assert.That(IsBleedSuppressed(healer, "ArmLeft"), Is.False,
                "treating another character must not bandage the healer");
            Assert.That(IsBleedSuppressed(healer, "ArmRight"), Is.False,
                "treating another character must not bandage the healer");
        });
    }

    [Test]
    public async Task MissingSelectedPartDoesNotFallBackToAnotherPart()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var healer = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        await EnsureMob(patient);
        await EnsureMob(healer);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out var arm), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(patient);
            Assert.That(_anatomy.SeverPart(patient, arm, anatomy,
                SEntMan.GetComponent<MedicalPartComponent>(arm)), Is.True);

            SetBleeding(patient, "ArmRight", 5f);
            SetBleeding(healer, "ArmRight", 5f);

            // Simulate a stale selection after the part was lost; the bandage must fail closed,
            // not silently move to a different limb.
            SelectPart(patient, "ArmLeft");
            SelectPart(healer, "ArmRight");
        });

        await UseBandage(healer, patient);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBleedSuppressed(patient, "ArmRight"), Is.False,
                "a bandage for a missing selected part must not treat another limb");
            Assert.That(IsBleedSuppressed(healer, "ArmRight"), Is.False);
        });
    }

    [Test]
    public async Task SpeciesSpecificPartSelectionUsesPatientAnatomy()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobVulpkanin", TestMap!.GridCoords);
        var healer = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);

        await Server.WaitAssertion(() =>
        {
            var profileSystem = SEntMan.System<HumanoidProfileSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(
                new ProtoId<SpeciesPrototype>("Vulpkanin"), Sex.Unsexed);
            profileSystem.ApplyProfileTo(patient, profile);
            SEntMan.DisableEnvironmentalDamage(patient);
            Assert.That(_anatomy.EnsureAnatomy(patient, out _), Is.True);
            Assert.That(_anatomy.TryGetPart(patient, "Tail", out _), Is.True);
        });
        await EnsureMob(healer);

        await Server.WaitAssertion(() =>
        {
            SetBleeding(patient, "Tail", 5f);
            SetBleeding(patient, "Head", 5f);
            SetBleeding(healer, "ArmLeft", 5f);

            SelectPart(patient, "Tail");
            SelectPart(healer, "ArmLeft");
        });

        await UseBandage(healer, patient);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBleedSuppressed(patient, "Tail"), Is.True,
                "a human healer must be able to treat the patient's selected species-specific part");
            Assert.That(IsBleedSuppressed(patient, "Head"), Is.False);
            Assert.That(IsBleedSuppressed(healer, "ArmLeft"), Is.False);
        });
    }

    [Test]
    public async Task NoSelectionFallsBackToMostDamagedPart()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var healer = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        await EnsureMob(patient);
        await EnsureMob(healer);

        await Server.WaitAssertion(() =>
        {
            var blunt = new ProtoId<DamageTypePrototype>("Blunt");
            var small = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(5));
            var large = new DamageSpecifier(_proto.Index(blunt), FixedPoint2.New(20));
            Assert.That(_damage.TryChangePartDamage(patient, "ArmLeft", small), Is.True);
            Assert.That(_damage.TryChangePartDamage(patient, "ArmRight", large), Is.True);

            SetBleeding(patient, "ArmLeft", 5f);
            SetBleeding(patient, "ArmRight", 5f);
            SelectPart(patient, null);
            SelectPart(healer, "ArmLeft");
        });

        await UseBandage(healer, patient);

        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBleedSuppressed(patient, "ArmRight"), Is.True,
                "with no explicit patient selection the most damaged part is the fallback");
            Assert.That(IsBleedSuppressed(patient, "ArmLeft"), Is.False);
            Assert.That(IsBleedSuppressed(healer, "ArmLeft"), Is.False);
        });
    }
}
