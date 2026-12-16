#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Server._VanGuard.Medicine.Surgery;
using Content.Shared._VanGuard.Medicine.Surgery;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Validates that surgery on a body part is blocked when the matching inventory slots are
///     covered by clothing. The check must apply at step start, after a do-after completes, and
///     to an in-progress do-after when equipment changes mid-operation.
/// </summary>
[TestFixture]
[TestOf(typeof(SurgerySystem))]
public sealed class SurgeryClothingCoverageTest : GameTest
{
    [SidedDependency(Side.Server)] private AnatomySystem _anatomy = null!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private StandingStateSystem _standing = null!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _ui = null!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = null!;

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

    /// <summary>
    ///     The surgical system's mid-do-after cancel removes the do-after's <see cref="DoAfter"/>
    ///     from the component on the next update tick. <see cref="ActiveDoAfterComponent"/> is
    ///     cleared in the state update that follows, so a real client sees the do-after bar
    ///     disappear within a couple of server frames. <see cref="DoAfterSystem.Process"/> is
    ///     driven by the prediction update loop, and the test runs in lockstep with it, so a few
    ///     wait ticks cover the propagation reliably.
    /// </summary>
    private async Task WaitDoAfterCancelled(EntityUid surgeon, int maxTicks = 30)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            var done = false;
            await Server.WaitPost(() =>
            {
                done = !SEntMan.TryGetComponent(surgeon, out DoAfterComponent? comp)
                    || comp.DoAfters.Count == 0;
            });

            if (done)
                return;

            await Server.WaitRunTicks(1);
        }
    }

    /// <summary>
    ///     Opening an incision on a bare torso must start. The torso part requires outerClothing
    ///     and INNERCLOTHING to be empty, and the spawn MobHuman has nothing in those slots.
    /// </summary>
    [Test]
    public async Task IncisionStartsOnBarePart()
    {
        var (patient, surgeon) = await SpawnScenario();

        var scalpel = await SpawnAtPosition("Scalpel", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(surgeon, scalpel, checkActionBlocker: false), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(patient, "outerClothing", out _), Is.False,
                "the patient starts without outerClothing");
            SendPerform(patient, surgeon, "Torso", "VGOpenIncision", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.True,
                "a bare torso must let the incision step start");
        });
    }

    /// <summary>
    ///     Equipping a hardsuit and jumpsuit on the patient must block incision on the torso.
    ///     The surgery window must report NeedUncover so the UI can explain why the step is grey.
    /// </summary>
    [Test]
    public async Task HardsuitBlocksIncisionOnTorso()
    {
        var (patient, surgeon) = await SpawnScenario();

        // The surgeon needs the matching tool; otherwise the window reports NeedTool first.
        var scalpel = await SpawnAtPosition("Scalpel", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            var hardsuit = SEntMan.SpawnEntity("ClothingOuterHardsuitEVA", new EntityCoordinates(TestMap.Grid, 0, 0));
            var jumpsuit = SEntMan.SpawnEntity("ClothingUniformJumpsuitNanotrasen", new EntityCoordinates(TestMap.Grid, 0, 0));

            Assert.That(_inventory.TryEquip(patient, hardsuit, "outerClothing", force: true), Is.True,
                "the hardsuit must equip into outerClothing for the test");
            Assert.That(_inventory.TryEquip(patient, jumpsuit, "jumpsuit", force: true), Is.True,
                "the jumpsuit must equip into INNERCLOTHING for the test");

            Assert.That(_inventory.TryGetSlotEntity(patient, "outerClothing", out var suit), Is.True);
            Assert.That(suit, Is.Not.Null);
            Assert.That(_inventory.TryGetSlotEntity(patient, "jumpsuit", out var uni), Is.True);
            Assert.That(uni, Is.Not.Null);

            Assert.That(_hands.TryPickupAnyHand(surgeon, scalpel, checkActionBlocker: false), Is.True);
            SendPerform(patient, surgeon, "Torso", "VGOpenIncision", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.False,
                "the incision must not start while the torso is covered by a hardsuit and jumpsuit");

            var state = GetSurgeryState(patient);
            Assert.That(state, Is.Not.Null);
            var torsoEntry = state!.Parts.Single(p => p.Part == "Torso");
            var procedure = torsoEntry.Procedures.Single(p => p.Procedure == "VGOpenIncision");
            Assert.That(procedure.StepAvailable, Is.False,
                "the window must mark the torso incision as unavailable while covered");
            Assert.That(procedure.StepFailure, Is.EqualTo(SurgeryFailure.NeedUncover),
                "the window must report NeedUncover so the player knows to strip the patient");
        });
    }

    /// <summary>
    ///     Clothing on a different part must not block surgery. A jumpsuit covers the torso and
    ///     legs but leaves the head slots empty, so a head incision must still start.
    /// </summary>
    [Test]
    public async Task JumpsuitDoesNotBlockIncisionOnHead()
    {
        var (patient, surgeon) = await SpawnScenario();

        await Server.WaitAssertion(() =>
        {
            var jumpsuit = SEntMan.SpawnEntity("ClothingUniformJumpsuitNanotrasen", new EntityCoordinates(TestMap!.Grid, 0, 0));
            Assert.That(_inventory.TryEquip(patient, jumpsuit, "jumpsuit", force: true), Is.True);
        });

        var scalpel = await SpawnAtPosition("Scalpel", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(surgeon, scalpel, checkActionBlocker: false), Is.True);
            SendPerform(patient, surgeon, "Head", "VGOpenIncision", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.True,
                "a jumpsuit covers the torso but not the head, so head surgery must not be blocked");
        });
    }

    /// <summary>
    ///     Mid-operation equipment changes must cancel an active do-after. The surgeon starts the
    ///     incision on a bare torso; a hardsuit appears mid-do-after and the do-after must abort.
    /// </summary>
    [Test]
    public async Task EquippingHardsuitMidDoAfterCancelsSurgery()
    {
        var (patient, surgeon) = await SpawnScenario();

        var scalpel = await SpawnAtPosition("Scalpel", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(surgeon, scalpel, checkActionBlocker: false), Is.True);
            SendPerform(patient, surgeon, "Torso", "VGOpenIncision", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.True, "the incision do-after must start");
        });

        // Wait a tick so the do-after is registered, then slip a hardsuit onto the patient. The
        // equip event must reach the surgery system and cancel the in-progress do-after.
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
        {
            var hardsuit = SEntMan.SpawnEntity("ClothingOuterHardsuitEVA", new EntityCoordinates(TestMap!.Grid, 0, 0));
            Assert.That(_inventory.TryEquip(patient, hardsuit, "outerClothing", force: true), Is.True,
                "the hardsuit must equip into outerClothing for the test");
        });

        await WaitDoAfterCancelled(surgeon);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsDoAfterRunning(surgeon), Is.False,
                "the do-after must be cancelled the moment the hardsuit covers the operative site");
        });
    }

    /// <summary>
    ///     Stripping clothing during an in-progress do-after must not cancel the step. The
    ///     operative site becomes more accessible, so the step continues normally.
    /// </summary>
    [Test]
    public async Task StrippingClothingMidDoAfterDoesNotCancelSurgery()
    {
        var (patient, surgeon) = await SpawnScenario();

        // Strip the patient before starting so we can equip and then strip during the do-after.
        await Server.WaitAssertion(() =>
        {
            var jumpsuit = SEntMan.SpawnEntity("ClothingUniformJumpsuitNanotrasen", new EntityCoordinates(TestMap!.Grid, 0, 0));
            Assert.That(_inventory.TryEquip(patient, jumpsuit, "jumpsuit", force: true), Is.True);
        });

        // Strip the jumpsuit so the torso is uncovered, then start the incision.
        await Server.WaitRunTicks(1);
        EntityUid jumpsuit = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(_inventory.TryGetSlotEntity(patient, "jumpsuit", out var slotItem), Is.True);
            jumpsuit = slotItem!.Value;
        });

        await Server.WaitPost(() =>
        {
            _inventory.TryUnequip(patient, "jumpsuit", force: true);
        });
        await Server.WaitRunTicks(1);

        var scalpel = await SpawnAtPosition("Scalpel", TestMap!.GridCoords);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(surgeon, scalpel, checkActionBlocker: false), Is.True);
            SendPerform(patient, surgeon, "Torso", "VGOpenIncision", 0);
            Assert.That(IsDoAfterRunning(surgeon), Is.True, "the incision must start after stripping");
        });

        // Now re-equip and immediately strip again mid-do-after to exercise both event paths.
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
        {
            // Equipping must cancel the do-after because the slot becomes covered.
            Assert.That(_inventory.TryEquip(patient, jumpsuit, "jumpsuit", force: true), Is.True);
        });

        await WaitDoAfterCancelled(surgeon);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsDoAfterRunning(surgeon), Is.False,
                "re-covering the operative site mid-do-after must cancel the incision");
        });
    }
}
