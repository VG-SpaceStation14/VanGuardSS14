using System.Linq;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.Physics.Events;

namespace Content.Server._VanGuard.Footprints;

/// <summary>
/// Picks up a small amount of puddle reagent when a footstep emitter steps into it.
/// </summary>
/// <remarks>
/// The reagent belongs to the footwear that picked it up: swapping shoes drops whatever the previous
/// pair was carrying, so a reservoir picked up in boots can never turn into barefoot prints. Because
/// the pick-up happens on contact instead of on leaving the puddle, the very next step already
/// leaves a track.
/// </remarks>
public sealed partial class PuddleFootprintSystem : EntitySystem
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private FootprintSystem _footprints = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PuddleFootprintComponent, StepTriggeredOnEvent>(OnPuddleStepped);
        SubscribeLocalEvent<PuddleFootprintComponent, StartCollideEvent>(OnPuddleEntered);
    }

    private void OnPuddleStepped(Entity<PuddleFootprintComponent> puddleEnt, ref StepTriggeredOnEvent args)
    {
        TryPickUp(puddleEnt, args.Tripper);
    }

    private void OnPuddleEntered(Entity<PuddleFootprintComponent> puddleEnt, ref StartCollideEvent args)
    {
        TryPickUp(puddleEnt, args.OtherEntity);
    }

    private void TryPickUp(Entity<PuddleFootprintComponent> puddleEnt, EntityUid walker)
    {
        if (TerminatingOrDeleted(puddleEnt) || TerminatingOrDeleted(walker))
            return;

        if (!TryComp<PuddleComponent>(puddleEnt, out var puddle)
            || !TryComp<FootprintEmitterComponent>(walker, out var emitter)
            || !TryComp<SolutionManagerComponent>(walker, out var manager)
            || !_solutions.ResolveSolution(puddleEnt.Owner, puddle.SolutionName, ref puddle.Solution, out var puddleSolution))
            return;

        if (puddleSolution.Contents.Count == 0)
            return;

        var total = puddleSolution.Contents.Sum(reagent => reagent.Quantity.Float());
        var water = puddleSolution.Contents
            .Where(reagent => reagent.Reagent.Prototype == "Water")
            .Sum(reagent => reagent.Quantity.Float());

        if (total <= 0f || water / total * 100f > puddleEnt.Comp.WaterThresholdPercent)
            return;

        // The reservoir belongs to the footwear that picked it up.
        var footwear = _inventory.TryGetSlotEntity(walker, "shoes", out var shoes) ? shoes : null;
        if (emitter.FootwearSource != footwear)
        {
            _footprints.ClearCarriedLiquids(walker, emitter);
            emitter.FootwearSource = footwear;
        }

        var standing = !_standing.IsDown(walker);
        if (!TryResolveCarrierSolution(walker, emitter, manager, standing, out var carrier, out var carrierEnt))
            return;

        var free = carrier.MaxVolume.Float() - carrier.Volume.Float();
        if (free <= 0f)
            return;

        // A single step picks up a fraction of a full reservoir, so it takes a few passes through
        // the puddle to leave a good trail.
        var perContact = MathF.Min(
            MathF.Max(0.5f, carrier.MaxVolume.Float() * 0.25f),
            puddleEnt.Comp.TransferVolume);

        var transfer = MathF.Min(perContact, MathF.Min(free, puddleSolution.Volume.Float()));
        if (transfer <= 0f)
            return;

        var split = _solutions.SplitSolution(puddle.Solution!.Value, transfer);
        _solutions.AddSolution(carrierEnt, split);
    }

    private bool TryResolveCarrierSolution(
        EntityUid walker,
        FootprintEmitterComponent emitter,
        SolutionManagerComponent manager,
        bool standing,
        out Solution solution,
        out Entity<SolutionComponent> solutionEnt)
    {
        var source = (walker, manager);

        if (standing)
        {
            var resolved = _solutions.ResolveSolution(
                source,
                emitter.FootsSolutionName,
                ref emitter.FootsSolution,
                out var foots);

            if (!resolved || foots == null)
            {
                solution = default!;
                solutionEnt = default;
                return false;
            }

            solution = foots;
            solutionEnt = emitter.FootsSolution!.Value;
            return true;
        }

        var resolvedBody = _solutions.ResolveSolution(
            source,
            emitter.BodySurfaceSolutionName,
            ref emitter.BodySurfaceSolution,
            out var body);

        if (!resolvedBody || body == null)
        {
            solution = default!;
            solutionEnt = default;
            return false;
        }

        solution = body;
        solutionEnt = emitter.BodySurfaceSolution!.Value;
        return true;
    }
}
