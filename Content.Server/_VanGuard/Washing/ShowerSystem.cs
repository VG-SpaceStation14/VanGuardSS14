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
/// contamination off their body and clothing.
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
}
