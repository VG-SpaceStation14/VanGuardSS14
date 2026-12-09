using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Washing;

/// <summary>
/// Sprays water on everyone standing under a running shower, wetting them gradually and rinsing
/// contamination off their body and clothing. The running water stream is a separate client-visible
/// entity so it can be drawn above the people under it, like in the reference.
/// </summary>
public sealed partial class ShowerSystem : EntitySystem
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedWashingSystem _washing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private readonly HashSet<Entity<WetnessComponent>> _wetTargets = new();
    private readonly HashSet<Entity<ContaminationComponent>> _dirtyTargets = new();
    private readonly HashSet<EntityUid> _washed = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShowerComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<ShowerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ShowerComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ShowerComponent, ItemToggleComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var shower, out var toggle, out var xform))
        {
            if (!toggle.Activated || now < shower.NextUpdate)
                continue;

            shower.NextUpdate = now + shower.Interval;

            if (!_solutions.TryGetSolution(uid, shower.SolutionName, out var solutionEnt, out var solution)
                || solutionEnt == null
                || solution == null)
            {
                continue;
            }

            if (solution.GetTotalPrototypeQuantity(WaterReagent).Float() < shower.WaterPerTick)
                continue;

            // Wet targets are the people (and creatures) under the water; dirty targets cover items
            // lying on the same tile, so a shower also rinses off dropped clothing.
            _wetTargets.Clear();
            _dirtyTargets.Clear();
            _washed.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, shower.Range, _wetTargets);
            _lookup.GetEntitiesInRange(xform.Coordinates, shower.Range, _dirtyTargets);

            foreach (var target in _wetTargets)
            {
                if (target.Owner == uid || !_washed.Add(target.Owner))
                    continue;

                _washing.Wash(target.Owner, shower.WetnessPerTick, shower.WashPerTick);
            }

            foreach (var target in _dirtyTargets)
            {
                if (target.Owner == uid || !_washed.Add(target.Owner))
                    continue;

                _washing.Wash(target.Owner, 0f, shower.WashPerTick, washEquipment: false);
            }

            if (_washed.Count > 0)
                _solutions.RemoveReagent(solutionEnt.Value, WaterReagent, shower.WaterPerTick);
        }
    }

    /// <summary>
    /// A shower saved in the running state still needs its water stream.
    /// </summary>
    private void OnStartup(Entity<ShowerComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<ItemToggleComponent>(ent.Owner, out var toggle) && toggle.Activated)
            StartSpray(ent);
    }

    private void OnToggled(Entity<ShowerComponent> ent, ref ItemToggledEvent args)
    {
        if (args.Activated)
            StartSpray(ent);
        else
            StopSpray(ent);
    }

    private void OnShutdown(Entity<ShowerComponent> ent, ref ComponentShutdown args)
    {
        StopSpray(ent);
    }

    private void StartSpray(Entity<ShowerComponent> shower)
    {
        if (shower.Comp.Spray is { } existing && !TerminatingOrDeleted(existing))
            return;

        if (!ProtoMan.HasIndex<EntityPrototype>(shower.Comp.SprayPrototype))
            return;

        var showerXform = Transform(shower.Owner);
        var spray = Spawn(shower.Comp.SprayPrototype, showerXform.Coordinates);

        var sprayXform = Transform(spray);
        sprayXform.LocalRotation = showerXform.LocalRotation;

        shower.Comp.Spray = spray;
    }

    private void StopSpray(Entity<ShowerComponent> shower)
    {
        if (shower.Comp.Spray is not { } spray)
            return;

        shower.Comp.Spray = null;

        if (!TerminatingOrDeleted(spray))
            QueueDel(spray);
    }
}
