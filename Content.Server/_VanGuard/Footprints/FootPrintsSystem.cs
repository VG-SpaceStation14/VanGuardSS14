using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Gravity;
using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.Chasm;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Standing;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VanGuard.Footprints;

/// <summary>
/// Emits foot and drag marks when a footprint emitter moves far enough across a grid.
/// </summary>
public sealed partial class FootprintSystem : EntitySystem
{
    private const int MaxFootprintsOnTile = 6;
    private const int MaxDragMarksOnTile = 10;

    /// <summary>
    /// Contamination above this leaves visible tracks even when no liquid is on the feet.
    /// </summary>
    private const float MinTrackContamination = 0.15f;

    /// <summary>
    /// Contamination rubbed off the feet by every track, so bloody footprints do not last forever.
    /// </summary>
    private const float TrackContaminationCost = 0.05f;

    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private GravitySystem _gravity = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPuddleSystem _puddles = default!;
    [Dependency] private Content.Shared._VanGuard.Contamination.SharedContaminationSystem _contamination = default!;

    private EntityQuery<SolutionManagerComponent> _solutionManagers;
    private EntityQuery<PhysicsComponent> _bodies;
    private EntityQuery<StandingStateComponent> _standing;
    private EntityQuery<FootprintComponent> _prints;
    private EntityQuery<PressureProtectionComponent> _pressure;
    private EntityQuery<ChasmComponent> _chasms;
    private readonly HashSet<Entity<FootprintComponent>> _nearbyPrints = new();
    private readonly List<EntityUid> _printsToRemove = new();

    /// <summary>
    /// Prints waiting to be spawned. Spawning during a move event would add a new entity to the
    /// grid in the middle of its traversal, which makes the grid complain about moving entities
    /// while another entity is being moved, so prints are created on the next update instead.
    /// </summary>
    private readonly List<PendingPrint> _pendingPrints = new();

    private readonly record struct PendingPrint(
        EntityUid Emitter,
        EntityUid Grid,
        Vector2i Tile,
        EntityCoordinates Coordinates,
        Angle Rotation,
        string State,
        bool Standing,
        Color Color,
        string Dna,
        ProtoId<ReagentPrototype>? Reagent,
        Solution? Solution,
        Entity<SolutionComponent>? SolutionEntity);

    public override void Initialize()
    {
        base.Initialize();

        _solutionManagers = GetEntityQuery<SolutionManagerComponent>();
        _bodies = GetEntityQuery<PhysicsComponent>();
        _standing = GetEntityQuery<StandingStateComponent>();
        _prints = GetEntityQuery<FootprintComponent>();
        _pressure = GetEntityQuery<PressureProtectionComponent>();
        _chasms = GetEntityQuery<ChasmComponent>();

        SubscribeLocalEvent<FootprintEmitterComponent, ComponentStartup>(OnEmitterStarted);
        SubscribeLocalEvent<FootprintEmitterComponent, DidEquipEvent>(OnFootwearChanged);
        SubscribeLocalEvent<FootprintEmitterComponent, DidUnequipEvent>(OnFootwearChanged);
        SubscribeLocalEvent<FootprintEmitterComponent, MapInitEvent>(OnEmitterMapInit);
        SubscribeLocalEvent<FootprintEmitterComponent, MoveEvent>(OnEmitterMoved);
        SubscribeLocalEvent<FootprintComponent, SolutionChangedEvent>(OnFootprintSolutionChanged);
        SubscribeLocalEvent<ChasmComponent, ComponentStartup>(OnChasmStarted);
    }

    private void OnFootprintSolutionChanged(Entity<FootprintComponent> ent, ref SolutionChangedEvent args)
    {
        if (args.Solution.Comp.Id != ent.Comp.ContainerName
            || !TryComp<AppearanceComponent>(ent, out var appearance)
            || !_solutions.ResolveSolution(ent.Owner,
                ent.Comp.ContainerName,
                ref ent.Comp.SolutionContainer,
                out var solution))
            return;

        _appearance.SetData(ent.Owner,
            FootprintVisualParameter.TrackColor,
            _puddles.GetSolutionColor(solution),
            appearance);
    }

    private void OnEmitterMapInit(Entity<FootprintEmitterComponent> ent, ref MapInitEvent args)
    {
        // EnsureSolution returns false when it creates a new default solution, but still fills
        // the out parameter. Both solutions need their capacity even in that case.
        _solutions.EnsureSolution(ent.Owner, ent.Comp.FootsSolutionName, out var foots);
        foots.Comp.Solution.MaxVolume = FixedPoint2.New(5);

        _solutions.EnsureSolution(ent.Owner, ent.Comp.BodySurfaceSolutionName, out var body);
        body.Comp.Solution.MaxVolume = FixedPoint2.New(15);
    }

    /// <summary>
    /// Swapping shoes drops the liquids the previous pair was carrying, so tracks cannot turn from
    /// shoeprints into barefoot prints after taking the shoes off.
    /// </summary>
    private void OnFootwearChanged(Entity<FootprintEmitterComponent> ent, ref DidEquipEvent args)
    {
        // Unequipping happens while an inventory or even the whole map is being torn down, and the
        // mob may already be terminating.
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (args.Slot == "shoes")
            DropCarriedLiquids(ent);
    }

    private void OnFootwearChanged(Entity<FootprintEmitterComponent> ent, ref DidUnequipEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (args.Slot == "shoes")
            DropCarriedLiquids(ent);
    }

    private void DropCarriedLiquids(Entity<FootprintEmitterComponent> ent)
    {
        ClearCarriedLiquids(ent.Owner, ent.Comp);
        ent.Comp.FootwearSource = null;
    }

    private void OnEmitterStarted(Entity<FootprintEmitterComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.WalkStepInterval = MathF.Max(0f, ent.Comp.WalkStepInterval + _random.NextFloat(-0.05f, 0.05f));
    }

    private void OnEmitterMoved(Entity<FootprintEmitterComponent> ent, ref MoveEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner) || !_solutionManagers.TryComp(ent, out var manager))
            return;

        // Whatever the previous footwear picked up leaves with it.
        var footwear = _inventory.TryGetSlotEntity(ent.Owner, "shoes", out var shoes) ? shoes : null;
        if (ent.Comp.FootwearSource != footwear)
        {
            ClearCarriedLiquids(ent.Owner, ent.Comp);
            ent.Comp.FootwearSource = footwear;
        }

        var standing = !_standing.TryComp(ent, out var pose) || pose.Standing;

        Solution? solution = null;
        Entity<SolutionComponent>? solutionEnt = null;
        var stainColor = Color.White;
        var stainDna = string.Empty;
        ProtoId<ReagentPrototype>? stainReagent = null;
        EntityUid trackSource = default;
        var feetSource = false;
        var hasSource = false;

        if (TryResolveEmitterSolution(ent, manager, standing, out var emitterSolution, out var emitterSolutionEnt)
            && emitterSolution.Volume > 0)
        {
            solution = emitterSolution;
            solutionEnt = emitterSolutionEnt;
            hasSource = true;
        }
        else if (TryGetStainTrack(ent.Owner, standing, out stainColor, out stainDna, out stainReagent, out trackSource, out feetSource))
        {
            // A bloody or dirty character tracks the stain itself, not only liquids picked up from
            // puddles, so washing the shoes stops the prints even without a puddle involved.
            hasSource = true;
        }

        if (!hasSource
            || !_bodies.TryComp(ent, out var body)
            || body.BodyStatus == BodyStatus.InAir
            || _gravity.IsWeightless(ent.Owner))
            return;

        var xform = Transform(ent);
        var map = _transforms.GetMapCoordinates((ent, xform));
        if (!_maps.TryFindGridAt(map, out var gridUid, out var grid))
            return;

        var interval = standing ? ent.Comp.WalkStepInterval : ent.Comp.DragMarkInterval;
        if ((xform.LocalPosition - ent.Comp.LastStepPosition).Length() <= interval)
            return;

        var tile = _maps.GetTileRef((gridUid, grid), xform.Coordinates);
        if (IsChasmTile(gridUid, tile.GridIndices))
            return;

        if (!HasRoomForAnotherPrint(gridUid, tile.GridIndices, standing))
            return;

        ent.Comp.IsRightStep = !ent.Comp.IsRightStep;

        var type = standing ? ClassifyPrint(ent.Owner) : FootprintVisualType.DragMark;
        var state = RandomState(type, ent.Comp);

        var rotation = standing
            ? xform.LocalRotation + Angle.FromDegrees(180f)
            : (xform.LocalPosition - ent.Comp.LastStepPosition).ToAngle() + Angle.FromDegrees(-90f);

        var color = solution != null ? _puddles.GetSolutionColor(solution) : stainColor;

        _pendingPrints.Add(new PendingPrint(
            ent.Owner,
            gridUid,
            tile.GridIndices,
            PrintCoordinates(gridUid, ent.Comp, xform, standing),
            rotation,
            state,
            standing,
            color,
            stainDna,
            stainReagent,
            solution,
            solutionEnt));

        ent.Comp.LastStepPosition = xform.LocalPosition;

        if (solution == null && trackSource != default)
        {
            // Every print wears the stain down, so dirty shoes or feet leave a few tracks and then
            // stop instead of tracking forever.
            if (feetSource && TryComp<ContaminationComponent>(ent.Owner, out var feet))
            {
                feet.FeetLevel = MathF.Max(0f, feet.FeetLevel - TrackContaminationCost);
                Dirty(ent.Owner, feet);
            }
            else
            {
                _contamination.TryWash((trackSource, (ContaminationComponent?) null), TrackContaminationCost);
            }
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        foreach (var pending in _pendingPrints)
        {
            if (!TryComp<MapGridComponent>(pending.Grid, out _)
                || !TryComp<FootprintEmitterComponent>(pending.Emitter, out var emitter)
                || !pending.Coordinates.IsValid(EntityManager))
                continue;

            if (!HasRoomForAnotherPrint(pending.Grid, pending.Tile, pending.Standing))
                continue;

            var print = Spawn(pending.Standing ? emitter.FootprintPrototype : emitter.DragMarkPrototype,
                pending.Coordinates);

            if (TryComp(print, out AppearanceComponent? appearance))
            {
                _appearance.SetData(print, FootprintVisualParameter.VisualState, pending.State, appearance);
                _appearance.SetData(print, FootprintVisualParameter.TrackColor, pending.Color, appearance);
            }

            if (Transform(print) is { } printXform)
                printXform.LocalRotation = pending.Rotation;

            if (pending.Solution == null)
            {
                AddStainEvidence(print, pending.Reagent, pending.Dna);
                continue;
            }

            if (pending.SolutionEntity is not { } emitterSolution
                || TerminatingOrDeleted(emitterSolution)
                || !TryComp<FootprintComponent>(print, out var printComp)
                || !_solutions.ResolveSolution(print, printComp.ContainerName, ref printComp.SolutionContainer, out _)
                || printComp.SolutionContainer is not { } printSolution)
                continue;

            var volume = pending.Standing ? emitter.TransferVolumeFoot : emitter.TransferVolumeDragMark;
            var split = _solutions.SplitSolution(emitterSolution, volume);
            _solutions.AddSolution(printSolution, split);
        }

        _pendingPrints.Clear();
    }

    /// <summary>
    /// Empties the liquids an emitter is carrying, so the next tracks come from its current
    /// footwear instead of whatever was picked up before.
    /// </summary>
    public void ClearCarriedLiquids(EntityUid walker, FootprintEmitterComponent emitter)
    {
        ClearCarrierSolution(walker, emitter.FootsSolutionName, ref emitter.FootsSolution);
        ClearCarrierSolution(walker, emitter.BodySurfaceSolutionName, ref emitter.BodySurfaceSolution);
    }

    private void ClearCarrierSolution(EntityUid uid, string name, ref Entity<SolutionComponent>? cache)
    {
        if (TerminatingOrDeleted(uid))
        {
            cache = null;
            return;
        }

        // Do not use a cached solution entity here: during inventory or map teardown the solution
        // entity can already be gone, and the cached overload asserts on that mismatch.
        if (!_solutions.TryGetSolution(uid, name, out var solutionEnt, out var solution))
        {
            cache = null;
            return;
        }

        cache = solutionEnt;

        if (solution.Volume <= 0)
            return;

        solution.RemoveAllSolution();
        _solutions.UpdateChemicals(solutionEnt.Value);
    }

    /// <summary>
    /// A tile that becomes a chasm swallows everything on it, including any foot
    /// or drag marks left there earlier, so they must be removed immediately.
    /// </summary>
    private void OnChasmStarted(Entity<ChasmComponent> ent, ref ComponentStartup args)
    {
        RemovePrintsOnChasmTile(ent);
    }

    private void RemovePrintsOnChasmTile(Entity<ChasmComponent> chasm)
    {
        var xform = Transform(chasm);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var indices = _maps.GetTileRef((gridUid, grid), xform.Coordinates).GridIndices;

        // Enumerate all prints and keep only those whose own tile is the chasm
        // tile: the enlarged/eroded tile lookup can miss prints that sit exactly
        // on a tile border, and neighbouring tiles' prints must be kept.
        _printsToRemove.Clear();
        var query = EntityQueryEnumerator<FootprintComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var printXform = Transform(uid);
            if (printXform.GridUid != gridUid)
                continue;

            if (_maps.GetTileRef((gridUid, grid), printXform.Coordinates).GridIndices != indices)
                continue;

            _printsToRemove.Add(uid);
        }

        foreach (var print in _printsToRemove)
        {
            QueueDel(print);
        }
    }

    /// <summary>
    /// Whether the tile holds an anchored chasm entity (<see cref="ChasmComponent"/>).
    /// Nothing may be tracked onto a chasm tile.
    /// </summary>
    private bool IsChasmTile(EntityUid grid, Vector2i indices)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        var anchored = _maps.GetAnchoredEntities(grid, gridComp, indices);
        while (anchored.MoveNext(out var ent))
        {
            if (_chasms.HasComponent(ent.Value))
                return true;
        }

        return false;
    }

    private bool TryResolveEmitterSolution(
        Entity<FootprintEmitterComponent> ent,
        SolutionManagerComponent manager,
        bool standing,
        out Solution solution,
        out Entity<SolutionComponent> solutionEnt)
    {
        solution = default!;
        solutionEnt = default;
        var managerEnt = (ent.Owner, manager);
        if (standing)
        {
            var resolved = _solutions.ResolveSolution(
                managerEnt,
                ent.Comp.FootsSolutionName,
                ref ent.Comp.FootsSolution,
                out var foots);

            if (!resolved || foots == null)
                return false;

            if (foots.MaxVolume.Float() <= 0)
                foots.MaxVolume = FixedPoint2.New(5);

            solution = foots;
            solutionEnt = ent.Comp.FootsSolution!.Value;
            return true;
        }

        var resolvedDrag = _solutions.ResolveSolution(
            managerEnt,
            ent.Comp.BodySurfaceSolutionName,
            ref ent.Comp.BodySurfaceSolution,
            out var body);

        if (!resolvedDrag || body == null)
            return false;

        if (body.MaxVolume.Float() <= 0)
            body.MaxVolume = FixedPoint2.New(15);

        solution = body;
        solutionEnt = ent.Comp.BodySurfaceSolution!.Value;
        return true;
    }

    private bool HasRoomForAnotherPrint(EntityUid grid, Vector2i tile, bool standing)
    {
        _nearbyPrints.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, tile, _nearbyPrints);

        var feet = 0;
        var drags = 0;
        foreach (var print in _nearbyPrints)
        {
            if (print.Comp.PrintType == PrintType.Foot)
                feet++;
            else
                drags++;
        }

        return standing ? feet < MaxFootprintsOnTile : drags < MaxDragMarksOnTile;
    }

    /// <summary>
    /// A track left by a stained character carries the reagent that stained it and the matching DNA,
    /// so it can be swabbed like any other piece of evidence.
    /// </summary>
    private void AddStainEvidence(EntityUid print, ProtoId<ReagentPrototype>? reagent, string dna)
    {
        if (TryComp<FootprintComponent>(print, out var printComp)
            && _solutions.ResolveSolution(print, printComp.ContainerName, ref printComp.SolutionContainer, out _)
            && printComp.SolutionContainer is { } solutionEnt)
        {
            var data = dna.Length > 0
                ? new List<ReagentData> { new DnaData { DNA = dna } }
                : null;

            _solutions.TryAddReagent(solutionEnt, reagent ?? BloodReagent, FixedPoint2.New(1), null, data);
        }

        if (dna.Length > 0)
        {
            var forensics = EnsureComp<ForensicsComponent>(print);
            if (forensics.DNAs.Add(dna))
                Dirty(print, forensics);
        }
    }

    /// <summary>
    /// Contamination a track can come from: the shoes while walking, the soles when barefoot, and
    /// the whole body while crawling.
    /// </summary>
    private bool TryGetStainTrack(
        EntityUid wearer,
        bool standing,
        out Color color,
        out string dna,
        out ProtoId<ReagentPrototype>? reagent,
        out EntityUid source,
        out bool feetSource)
    {
        color = Color.White;
        dna = string.Empty;
        reagent = null;
        source = default;
        feetSource = false;

        // Crawling drags the body, so it is the body stain that matters.
        if (!standing)
        {
            if (!TryComp<ContaminationComponent>(wearer, out var crawling)
                || crawling.Level < MinTrackContamination)
                return false;

            color = crawling.StainColor;
            dna = crawling.Dna.FirstOrDefault() ?? string.Empty;
            reagent = _contamination.GetAppearanceReagent(crawling);
            source = wearer;
            return true;
        }

        // Wearing shoes means the shoes decide: clean shoes on a dirty body leave clean prints.
        if (_inventory.TryGetSlotEntity(wearer, "shoes", out var shoes))
        {
            if (!TryComp<ContaminationComponent>(shoes, out var shoeContamination)
                || shoeContamination.Level < MinTrackContamination)
                return false;

            color = shoeContamination.StainColor;
            dna = shoeContamination.Dna.FirstOrDefault() ?? string.Empty;
            reagent = _contamination.GetAppearanceReagent(shoeContamination);
            source = shoes.Value;
            return true;
        }

        // Barefoot: only the soles count, so a body stain picked up from handling bloody shoes does
        // not turn clean feet into bloody footprints.
        if (TryComp<ContaminationComponent>(wearer, out var body)
            && body.FeetLevel >= MinTrackContamination)
        {
            color = body.FeetColor;
            dna = body.Dna.FirstOrDefault() ?? string.Empty;
            reagent = _contamination.GetAppearanceReagent(body);
            source = wearer;
            feetSource = true;
            return true;
        }

        return false;
    }

    private EntityCoordinates PrintCoordinates(
        EntityUid grid,
        FootprintEmitterComponent emitter,
        TransformComponent xform,
        bool standing)
    {
        if (!standing)
            return new EntityCoordinates(grid, xform.LocalPosition);

        var turn = emitter.IsRightStep
            ? Angle.FromDegrees(180f) + xform.LocalRotation
            : xform.LocalRotation;
        var offset = new Angle(turn).RotateVec(emitter.PlacementOffset);
        return new EntityCoordinates(grid, xform.LocalPosition + offset);
    }

    private FootprintVisualType ClassifyPrint(EntityUid wearer)
    {
        if (_inventory.TryGetSlotEntity(wearer, "outerClothing", out var outer)
            && _pressure.TryComp(outer, out _))
            return FootprintVisualType.SuitFootprint;

        return _inventory.TryGetSlotEntity(wearer, "shoes", out _)
            ? FootprintVisualType.ShoeFootprint
            : FootprintVisualType.BareFootprint;
    }

    private string RandomState(FootprintVisualType type, FootprintEmitterComponent emitter)
    {
        var states = type switch
        {
            FootprintVisualType.BareFootprint => emitter.IsRightStep ? emitter.RightBareFootState : emitter.LeftBareFootState,
            FootprintVisualType.ShoeFootprint => emitter.ShoeFootState,
            FootprintVisualType.SuitFootprint => emitter.PressureSuitFootState,
            FootprintVisualType.DragMark => emitter.DraggingStates,
            _ => emitter.LeftBareFootState,
        };

        return _random.Pick(states);
    }


}
