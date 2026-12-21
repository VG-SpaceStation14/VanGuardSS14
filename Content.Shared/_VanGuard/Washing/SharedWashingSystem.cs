using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Footprints;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Content.Shared.Inventory;

namespace Content.Shared._VanGuard.Washing;

/// <summary>
/// Composes the wetness, contamination and footprint systems into the single "wash this entity"
/// operation that washing stations and showers need.
/// </summary>
/// <remarks>
/// This deliberately does not own any state of its own: it is a sequencing helper over existing
/// systems, so there is exactly one place that knows what "washing a person" means.
/// </remarks>
public abstract partial class SharedWashingSystem : EntitySystem
{
    /// <summary>
    /// The reagent the washing stations and showers work with.
    /// </summary>
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    /// <summary>
    /// Slots that get washed together with the wearer. This includes carried gear such as a backpack
    /// or belt, because those surfaces are stained by the same dirty environment.
    /// </summary>
    private static readonly string[] WashableSlots = SharedContaminationSystem.ImmersionSlots;

    [Dependency] private SharedWetnessSystem _wetness = default!;
    [Dependency] private SharedContaminationSystem _contamination = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    /// <summary>
    /// Wets the entity, rinses contamination off its body and worn clothing, and clears the liquids
    /// that would otherwise keep leaving footprints and drag marks behind it.
    /// </summary>
    /// <param name="target">Entity being washed.</param>
    /// <param name="wetness">Wetness to add.</param>
    /// <param name="contamination">Contamination to rinse off.</param>
    /// <param name="washEquipment">Whether worn clothing is washed as well.</param>
    /// <remarks>
    /// A shower and a washing machine both work with water, so the water is put into the
    /// contamination solution and the standard chemistry pipeline runs over it. That way a reagent
    /// on the stain reacts with the water exactly as its reaction prototype describes, instead of
    /// simply vanishing.
    /// </remarks>
    public void Wash(EntityUid target, float wetness, float contamination, bool washEquipment = true)
    {
        if (wetness > 0f)
            _wetness.TryAddWetness((target, (WetnessComponent?) null), wetness);

        if (contamination > 0f)
        {
            WashWithWater(target, contamination);
            WashFeet(target, contamination);
            WashHands(target, contamination);

            if (washEquipment)
                WashEquipment(target, contamination);
        }

        ClearFootprintLiquids(target);

        // Washing a worn item (shoes, for example) must also clean the tracks it leaves. The
        // footprint emitter lives on the wearer, not on the item, so its reservoir is cleared here.
        if (_container.TryGetContainingContainer(target, out var container) && container.Owner != target)
            ClearFootprintLiquids(container.Owner);
    }

    /// <summary>
    /// Rinses contamination off the entity with water.
    /// </summary>
    private void WashWithWater(EntityUid target, float contamination)
    {
        _contamination.TryWashWithReagent(
            (target, (ContaminationComponent?) null),
            contamination,
            WaterReagent,
            FixedPoint2.New(contamination * ContaminationComponent.VolumeToLevel));
    }

    /// <summary>
    /// Clears the palms together with the body, so a washed character cannot keep printing walls.
    /// </summary>
    private void WashHands(EntityUid target, float amount)
    {
        if (TryComp<ContaminationComponent>(target, out var contamination) && contamination.HandLevel > 0f)
            _contamination.TryWashHands(target, amount);
    }

    /// <summary>
    /// Clears the soles together with the body, so a washed character does not keep leaving
    /// barefoot tracks.
    /// </summary>
    private void WashFeet(EntityUid target, float amount)
    {
        if (!TryComp<ContaminationComponent>(target, out var contamination) || contamination.FeetLevel <= 0f)
            return;

        contamination.FeetLevel = MathF.Max(0f, contamination.FeetLevel - amount);

        if (contamination.FeetLevel <= 0f)
            contamination.FeetColor = Color.White;

        Dirty(target, contamination);
    }

    private void WashEquipment(EntityUid wearer, float amount)
    {
        foreach (var slot in WashableSlots)
        {
            if (!_inventory.TryGetSlotEntity(wearer, slot, out var item))
                continue;

            _contamination.TryWashWithReagent(
                (item.Value, (ContaminationComponent?) null),
                amount,
                WaterReagent,
                FixedPoint2.New(amount * ContaminationComponent.VolumeToLevel));
        }
    }

    /// <summary>
    /// Empties the solutions the footprint emitter carries on the body. Without this a washed
    /// character keeps leaving drag marks and tracks of whatever it was covered in before.
    /// </summary>
    private void ClearFootprintLiquids(EntityUid target)
    {
        if (!TryComp<FootprintEmitterComponent>(target, out var emitter))
            return;

        ClearSolution(target, emitter.FootsSolutionName, ref emitter.FootsSolution);
        ClearSolution(target, emitter.BodySurfaceSolutionName, ref emitter.BodySurfaceSolution);
    }

    private void ClearSolution(EntityUid uid, string name, ref Entity<SolutionComponent>? cache)
    {
        if (!_solutions.ResolveSolution(uid, name, ref cache, out var solution))
            return;

        if (solution.Volume <= 0)
            return;

        solution.RemoveAllSolution();
        _solutions.UpdateChemicals(cache!.Value);
    }
}
