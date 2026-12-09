using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._VanGuard.Washing;

/// <summary>
/// Lets a person wash themselves at a <see cref="WashingStationComponent"/>: the wash wets them and
/// rinses off contamination.
/// </summary>
public sealed partial class WashingStationSystem : EntitySystem
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/bubbles.svg.192dpi.png"));

    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedWetnessSystem _wetness = default!;
    [Dependency] private SharedContaminationSystem _contamination = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WashingStationComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WashingStationComponent, WashingStationDoAfterEvent>(OnWashComplete);
    }

    private void OnGetVerbs(Entity<WashingStationComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        // Only mobs with body state can be washed.
        if (!HasComp<WetnessComponent>(args.User))
            return;

        if (!HasEnoughWater(ent))
            return;

        var user = args.User;
        var station = ent;

        args.Verbs.Add(new InteractionVerb
        {
            Act = () => StartWash(station, user),
            Icon = VerbIcon,
            Text = Loc.GetString("washing-station-verb"),
            Message = Loc.GetString("washing-station-verb-message"),
            DoContactInteraction = false,
        });
    }

    private void StartWash(Entity<WashingStationComponent> station, EntityUid user)
    {
        var args = new DoAfterArgs(EntityManager,
            user,
            station.Comp.WashDelay,
            new WashingStationDoAfterEvent(),
            station,
            target: user,
            used: station)
        {
            NeedHand = false,
            BreakOnDamage = true,
            BreakOnMove = true,
            MovementThreshold = 0.01f,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        _doAfter.TryStartDoAfter(args);
    }

    private void OnWashComplete(Entity<WashingStationComponent> station, ref WashingStationDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!TryConsumeWater(station))
        {
            _popup.PopupEntity(Loc.GetString("washing-station-dry"), args.User, args.User, PopupType.SmallCaution);
            return;
        }

        _wetness.TryAddWetness((args.User, (WetnessComponent?) null), station.Comp.Wetness);
        _contamination.TryWash((args.User, (ContaminationComponent?) null), ContaminationComponent.MaxLevel);

        _popup.PopupEntity(Loc.GetString("washing-station-washed"), args.User, args.User);

        args.Handled = true;
    }

    private bool HasEnoughWater(Entity<WashingStationComponent> station)
    {
        return TryGetWater(station, out _, out var solution)
               && solution != null
               && solution.GetTotalPrototypeQuantity(WaterReagent).Float() >= station.Comp.WaterPerUse;
    }

    private bool TryConsumeWater(Entity<WashingStationComponent> station)
    {
        if (!TryGetWater(station, out var solutionEnt, out var solution)
            || solutionEnt == null || solution == null)
            return false;

        if (solution.GetTotalPrototypeQuantity(WaterReagent).Float() < station.Comp.WaterPerUse)
            return false;

        _solutions.RemoveReagent(solutionEnt.Value, WaterReagent, station.Comp.WaterPerUse);
        return true;
    }

    private bool TryGetWater(
        Entity<WashingStationComponent> station,
        out Entity<SolutionComponent>? solutionEnt,
        out Solution? solution)
    {
        return _solutions.TryGetSolution(station.Owner, station.Comp.SolutionName, out solutionEnt, out solution);
    }
}
