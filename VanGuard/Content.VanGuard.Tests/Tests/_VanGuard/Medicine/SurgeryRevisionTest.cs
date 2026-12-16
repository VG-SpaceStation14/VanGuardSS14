#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Server._VanGuard.Medicine.Surgery;
using Content.Server.Stack;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Surgery;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Standing;
using Content.Shared.Stacks;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Exercises the real server surgery path (BUI message -> validation -> do-after -> effects),
///     not just the helper APIs.
/// </summary>
[TestFixture]
[TestOf(typeof(SurgerySystem))]
public sealed class SurgeryRevisionTest : GameTest
{
    [SidedDependency(Side.Server)] private AnatomySystem _anatomy = null!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private StandingStateSystem _standing = null!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _ui = null!;
    [SidedDependency(Side.Server)] private DamageableSystem _damageable = null!;
    [SidedDependency(Side.Server)] private IPrototypeManager _proto = null!;

    private async Task<(EntityUid Patient, EntityUid Surgeon)> SpawnScenario()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobHuman", TestMap.GridCoords);
        var surgeon = await SpawnAtPosition("MobHuman", TestMap.GridCoords);

        await Server.WaitAssertion(() =>
        {
            SEntMan.DisableEnvironmentalDamage(patient);
            SEntMan.DisableEnvironmentalDamage(surgeon);
            _standing.Down(patient, playSound: false, dropHeldItems: false, force: true);
            Assert.That(_anatomy.EnsureAnatomy(patient, out _), Is.True);
            Assert.That(_ui.TryOpenUi((patient, null), SurgeryUiKey.Key, surgeon), Is.True,
                "the surgeon must have the surgery window open");
        });
        await Server.WaitRunTicks(1);
        return (patient, surgeon);
    }

    private void SendPerform(EntityUid patient, EntityUid surgeon, string part, string procedure, int step)
    {
        var message = new SurgeryPerformMessage(part, procedure, step) { Actor = surgeon };
        SEntMan.EventBus.RaiseLocalEvent(patient, message, true);
    }

    private SurgeryBuiState? GetSurgeryState(EntityUid patient)
    {
        return _ui.TryGetUiState<SurgeryBuiState>((patient, null), SurgeryUiKey.Key, out var state)
            ? state
            : null;
    }

    private bool IsDoAfterRunning(EntityUid surgeon)
    {
        return SEntMan.HasComponent<ActiveDoAfterComponent>(surgeon);
    }

    private async Task GiveItem(EntityUid surgeon, string prototype, string? hand = null)
    {
        var item = await SpawnAtPosition(prototype, TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            if (hand == null)
                Assert.That(_hands.TryPickupAnyHand(surgeon, item, checkActionBlocker: false), Is.True);
            else
                Assert.That(_hands.TryPickup(surgeon, item, hand, checkActionBlocker: false), Is.True);
        });
        await Server.WaitRunTicks(1);
    }

    [Test]
    public async Task SurgeryRejectsSkippedStepAndMissingTool()
    {
        var (patient, surgeon) = await SpawnScenario();

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out var arm), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);

            // Step 0 (incision) needs a scalpel. With empty hands it must not start.
            SendPerform(patient, surgeon, "ArmLeft", "VGAmputateLimb", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.False, "a step without the right tool must not start");
            Assert.That(part.SurgeryState, Is.EqualTo(SurgeryStateFlags.None));

            var state = GetSurgeryState(patient);
            Assert.That(state, Is.Not.Null);
            var partEntry = state!.Parts.Single(p => p.Part == "ArmLeft");
            var procedure = partEntry.Procedures.Single(p => p.Procedure == "VGAmputateLimb");
            Assert.That(procedure.NextStep, Is.EqualTo(0));
            Assert.That(procedure.StepAvailable, Is.False);
            Assert.That(procedure.StepFailure, Is.EqualTo(SurgeryFailure.NeedTool));
        });

        // A saw is the right tool for step 1 but step 1 is not the next step yet.
        await GiveItem(surgeon, "Saw");
        await Server.WaitAssertion(() =>
        {
            SendPerform(patient, surgeon, "ArmLeft", "VGAmputateLimb", 1);
            Assert.That(IsDoAfterRunning(surgeon), Is.False, "the server must reject a skipped step");

            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out var arm), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            Assert.That(part.SurgeryState, Is.EqualTo(SurgeryStateFlags.None));
        });

        // Give the scalpel in the active hand after dropping the saw in the other one.
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.GetComponent<HandsComponent>(surgeon);
            foreach (var hand in hands.SortedHands.ToList())
            {
                if (_hands.TryGetHeldItem(surgeon, hand, out var held))
                    _hands.TryDrop(surgeon, held.Value, checkActionBlocker: false);
            }
        });
        await GiveItem(surgeon, "Scalpel");

        await Server.WaitAssertion(() =>
        {
            SendPerform(patient, surgeon, "ArmLeft", "VGAmputateLimb", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.True, "the incision should start with a scalpel in hand");
        });

        await Server.WaitRunTicks(130); // > 3 second incision at 30 Hz

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out var arm), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            Assert.That(part.SurgeryState.HasFlag(SurgeryStateFlags.SkinOpen), Is.True,
                "completing the incision must leave a real open skin state");

            var state = GetSurgeryState(patient);
            Assert.That(state, Is.Not.Null);
            var procedure = state!.Parts.Single(p => p.Part == "ArmLeft").Procedures
                .Single(p => p.Procedure == "VGAmputateLimb");
            Assert.That(procedure.NextStep, Is.EqualTo(1));
            Assert.That(procedure.StepAvailable, Is.False, "the saw is not held yet");
            Assert.That(procedure.StepFailure, Is.EqualTo(SurgeryFailure.NeedTool));
        });
    }

    [Test]
    public async Task AttachProcedureRecognisesOffHandLimbAndSeversVisualState()
    {
        var (patient, surgeon) = await SpawnScenario();
        EntityUid arm = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out arm), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(patient);
            var part = SEntMan.GetComponent<MedicalPartComponent>(arm);
            Assert.That(_anatomy.SeverPart(patient, arm, anatomy, part), Is.True);

            Assert.That(_anatomy.TryGetPart(patient, "Torso", out var torso), Is.True);
            var torsoPart = SEntMan.GetComponent<MedicalPartComponent>(torso);
            torsoPart.SurgeryState = SurgeryStateFlags.SkinOpen;
            SEntMan.Dirty(torso, torsoPart);

            // The state was changed directly in the test, so force the window to rebuild.
            _ui.CloseUi((patient, null), SurgeryUiKey.Key);
            Assert.That(_ui.TryOpenUi((patient, null), SurgeryUiKey.Key, surgeon), Is.True);
        });

        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var state = GetSurgeryState(patient);
            Assert.That(state, Is.Not.Null);
            var torso = state!.Parts.Single(p => p.Part == "Torso");
            var procedure = torso.Procedures.Single(p => p.Procedure == "VGAttachArmLeft");
            Assert.That(procedure.NextStep, Is.EqualTo(1));
            Assert.That(procedure.StepAvailable, Is.False);
            Assert.That(procedure.StepFailure, Is.EqualTo(SurgeryFailure.NeedLimb));

            // Put the severed limb in the empty hand while leaving the active hand empty.
            var hands = SEntMan.GetComponent<HandsComponent>(surgeon);
            var active = hands.SortedHands[0];
            var other = hands.SortedHands[1];
            _hands.SetActiveHand(surgeon, active);
            Assert.That(_hands.TryPickup(surgeon, arm, other, checkActionBlocker: false), Is.True);
            Assert.That(_hands.GetActiveItem(surgeon), Is.Null);
        });

        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var state = GetSurgeryState(patient);
            Assert.That(state, Is.Not.Null);
            var procedure = state!.Parts.Single(p => p.Part == "Torso").Procedures
                .Single(p => p.Procedure == "VGAttachArmLeft");
            Assert.That(procedure.StepAvailable, Is.True,
                "a matching severed limb in the off-hand must be recognised without a tool in the active hand");
            Assert.That(procedure.StepFailure, Is.EqualTo(SurgeryFailure.None));

            SendPerform(patient, surgeon, "Torso", "VGAttachArmLeft", 1);
            Assert.That(IsDoAfterRunning(surgeon), Is.True);
        });

        await Server.WaitRunTicks(220); // > 5 second attachment at 30 Hz

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out var attached), Is.True,
                "the limb must return to the anatomy");
            Assert.That(attached, Is.EqualTo(arm));
            Assert.That(_anatomy.TryGetPart(patient, "HandLeft", out _), Is.True,
                "the stored child hand must return with the arm");

            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(patient);
            Assert.That(anatomy.SeveredVisuals.ContainsKey("ArmLeft"), Is.False,
                "missing-limb visual data must be cleared after attachment");
            Assert.That(SEntMan.GetComponent<MedicalPartComponent>(arm).Severed, Is.False);
        });

        // The limb is already back, but the torso incision is still open. The attach procedure
        // must remain listed so its final closing step can still be reached.
        await Server.WaitAssertion(() =>
        {
            _ui.CloseUi((patient, null), SurgeryUiKey.Key);
            Assert.That(_ui.TryOpenUi((patient, null), SurgeryUiKey.Key, surgeon), Is.True);
        });

        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var state = GetSurgeryState(patient);
            Assert.That(state, Is.Not.Null);
            var torso = state!.Parts.Single(p => p.Part == "Torso");
            var procedure = torso.Procedures.SingleOrDefault(p => p.Procedure == "VGAttachArmLeft");
            Assert.That(procedure, Is.Not.Null,
                "the attach procedure must stay available while its closing step remains");
            Assert.That(procedure!.NextStep, Is.EqualTo(2));
            Assert.That(procedure.StepFailure, Is.EqualTo(SurgeryFailure.NeedTool));
        });
    }

    [Test]
    public async Task AttachRejectsWrongKindOfLimb()
    {
        var (patient, surgeon) = await SpawnScenario();
        EntityUid hand = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "HandRight", out hand), Is.True);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(patient);
            var handPart = SEntMan.GetComponent<MedicalPartComponent>(hand);
            Assert.That(_anatomy.SeverPart(patient, hand, anatomy, handPart), Is.True);

            // The missing arm slot accepts an arm, not the severed hand.
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out var arm), Is.True);
            var armPart = SEntMan.GetComponent<MedicalPartComponent>(arm);
            Assert.That(_anatomy.SeverPart(patient, arm, anatomy, armPart), Is.True);

            Assert.That(_anatomy.TryGetPart(patient, "Torso", out var torso), Is.True);
            var torsoPart = SEntMan.GetComponent<MedicalPartComponent>(torso);
            torsoPart.SurgeryState = SurgeryStateFlags.SkinOpen;
            SEntMan.Dirty(torso, torsoPart);

            Assert.That(_hands.TryPickupAnyHand(surgeon, hand, checkActionBlocker: false), Is.True);
        });

        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var state = GetSurgeryState(patient);
            Assert.That(state, Is.Not.Null);
            var procedure = state!.Parts.Single(p => p.Part == "Torso").Procedures
                .Single(p => p.Procedure == "VGAttachArmLeft");
            Assert.That(procedure.StepAvailable, Is.False);
            Assert.That(procedure.StepFailure, Is.EqualTo(SurgeryFailure.WrongLimb));

            SendPerform(patient, surgeon, "Torso", "VGAttachArmLeft", 1);
            Assert.That(IsDoAfterRunning(surgeon), Is.False, "a hand cannot be attached in the arm slot");
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out _), Is.False);
        });
    }
    [Test]
    public async Task ForeignAndCrossSpeciesArmCanBeAttachedAndCannotBeAttachedTwice()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var donor = await SpawnAtPosition("MobVulpkanin", TestMap.GridCoords);

        await Server.WaitAssertion(() =>
        {
            SEntMan.DisableEnvironmentalDamage(patient);
            SEntMan.DisableEnvironmentalDamage(donor);
            var anatomySystem = SEntMan.System<AnatomySystem>();
            Assert.That(anatomySystem.EnsureAnatomy(patient, out var patientAnatomy), Is.True);
            Assert.That(anatomySystem.EnsureAnatomy(donor, out var donorAnatomy), Is.True);

            // The patient's own arm is gone, so the slot is open for a donor arm.
            Assert.That(anatomySystem.TryGetPart(patient, "ArmLeft", out var ownArm), Is.True);
            Assert.That(anatomySystem.SeverPart(patient, ownArm, patientAnatomy,
                SEntMan.GetComponent<MedicalPartComponent>(ownArm)), Is.True);

            Assert.That(anatomySystem.TryGetPart(donor, "ArmLeft", out var donorArm), Is.True);
            var donorPart = SEntMan.GetComponent<MedicalPartComponent>(donorArm);
            Assert.That(anatomySystem.SeverPart(donor, donorArm, donorAnatomy, donorPart), Is.True);

            Assert.That(anatomySystem.CanAttachPart(patient, donorArm, donorPart),
                Is.EqualTo(AttachPartFailure.None), "a donor arm fits an open arm slot");
            Assert.That(anatomySystem.TryAttachPart(patient, donorArm, patientAnatomy, donorPart, out _),
                Is.EqualTo(AttachPartFailure.None));

            Assert.That(anatomySystem.TryGetPart(patient, "ArmLeft", out var attached), Is.True);
            Assert.That(attached, Is.EqualTo(donorArm));
            Assert.That(anatomySystem.CanAttachPart(patient, donorArm, donorPart),
                Is.Not.EqualTo(AttachPartFailure.None), "an already attached limb cannot be attached again");
        });
    }

    [Test]
    public async Task UnsupportedAugmentCannotBeAttachedToHuman()
    {
        await CreateTestMap();
        var patient = await SpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var vulp = await SpawnAtPosition("MobVulpkanin", TestMap.GridCoords);

        await Server.WaitAssertion(() =>
        {
            SEntMan.DisableEnvironmentalDamage(patient);
            SEntMan.DisableEnvironmentalDamage(vulp);
            var anatomySystem = SEntMan.System<AnatomySystem>();
            Assert.That(anatomySystem.EnsureAnatomy(patient, out _), Is.True);
            Assert.That(anatomySystem.EnsureAnatomy(vulp, out var vulpAnatomy), Is.True);
            Assert.That(anatomySystem.TryGetPart(vulp, "Tail", out var tail), Is.True);
            var tailPart = SEntMan.GetComponent<MedicalPartComponent>(tail);
            Assert.That(anatomySystem.SeverPart(vulp, tail, vulpAnatomy, tailPart), Is.True);

            Assert.That(anatomySystem.CanAttachPart(patient, tail, tailPart),
                Is.EqualTo(AttachPartFailure.Unsupported),
                "a human must not receive a tail just because a donor tail exists");
        });
    }

    [Test]
    public async Task AttachProcedureRejectsWrongTargetPart()
    {
        var (patient, surgeon) = await SpawnScenario();
        EntityUid arm = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "Torso", out var torso), Is.True);
            var torsoPart = SEntMan.GetComponent<MedicalPartComponent>(torso);
            torsoPart.SurgeryState = SurgeryStateFlags.SkinOpen;
            SEntMan.Dirty(torso, torsoPart);

            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out arm), Is.True);
            var armPart = SEntMan.GetComponent<MedicalPartComponent>(arm);
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(patient);
            Assert.That(_anatomy.SeverPart(patient, arm, anatomy, armPart), Is.True);

            _hands.TryPickupAnyHand(surgeon, arm, checkActionBlocker: false);
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            SendPerform(patient, surgeon, "ArmLeft", "VGAttachArmLeft", 1);
            Assert.That(IsDoAfterRunning(surgeon), Is.False,
                "the procedure is listed on the parent part, not on the missing limb itself");
            Assert.That(_anatomy.TryGetPart(patient, "ArmLeft", out _), Is.False);
        });
    }

    [Test]
    public async Task MedicatedSutureIsTheSutureToolAndConsumesOneUse()
    {
        var (patient, surgeon) = await SpawnScenario();
        EntityUid suture = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomy.TryGetPart(patient, "Torso", out var torso), Is.True);
            var torsoPart = SEntMan.GetComponent<MedicalPartComponent>(torso);
            torsoPart.SurgeryState = SurgeryStateFlags.SkinOpen;
            SEntMan.Dirty(torso, torsoPart);

            _ui.CloseUi((patient, null), SurgeryUiKey.Key);
            Assert.That(_ui.TryOpenUi((patient, null), SurgeryUiKey.Key, surgeon), Is.True);
        });

        suture = await SpawnAtPosition("MedicatedSuture", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            var tool = SEntMan.GetComponent<VGSurgeryToolComponent>(suture);
            Assert.That(tool.Kind, Is.EqualTo(new ProtoId<SurgeryToolKindPrototype>("VGSuture")));
            Assert.That(tool.ConsumeStack, Is.EqualTo(1));
            Assert.That(tool.OpensSurgeryWindow, Is.False,
                "ordinary medical-thread healing must not be stolen by the surgery window");

            Assert.That(_hands.TryPickupAnyHand(surgeon, suture, checkActionBlocker: false), Is.True);
            var stack = SEntMan.GetComponent<StackComponent>(suture);
            Assert.That(SEntMan.System<StackSystem>().GetCount((suture, stack)), Is.EqualTo(10));

            SendPerform(patient, surgeon, "Torso", "VGSutureIncision", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.True,
                "a held medical thread must satisfy the suture step tool requirement");
        });

        await Server.WaitRunTicks(130); // > 3 second suture step at 30 Hz

        await Server.WaitAssertion(() =>
        {
            var stack = SEntMan.GetComponent<StackComponent>(suture);
            Assert.That(SEntMan.System<StackSystem>().GetCount((suture, stack)), Is.EqualTo(9),
                "one suture must be spent per completed surgical step");

            Assert.That(_anatomy.TryGetPart(patient, "Torso", out var torso), Is.True);
            var part = SEntMan.GetComponent<MedicalPartComponent>(torso);
            Assert.That(part.SurgeryState.HasFlag(SurgeryStateFlags.SkinOpen), Is.False,
                "the suture step must close the incision");
        });
    }

    [Test]
    public async Task MedicalSutureStillStartsNormalHealingInteraction()
    {
        var (patient, surgeon) = await SpawnScenario();

        await Server.WaitAssertion(() =>
        {
            _ui.CloseUi((patient, null), SurgeryUiKey.Key);

            var bluntId = new ProtoId<DamageTypePrototype>("Blunt");
            var damage = new DamageSpecifier(_proto.Index(bluntId), 20);
            Assert.That(_damageable.TryChangeDamage(patient, damage), Is.True);
        });

        var suture = await SpawnAtPosition("MedicatedSuture", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(surgeon, suture, checkActionBlocker: false), Is.True);

            var ev = new AfterInteractEvent(surgeon, suture, patient,
                SEntMan.GetComponent<TransformComponent>(patient).Coordinates, canReach: true);
            SEntMan.EventBus.RaiseLocalEvent(suture, ev);

            Assert.That(_ui.IsUiOpen(patient, SurgeryUiKey.Key, surgeon), Is.False,
                "using medical thread on a patient must not open surgery");
            Assert.That(IsDoAfterRunning(surgeon), Is.True,
                "medical thread must still start its ordinary healing do-after");
        });
    }

}
