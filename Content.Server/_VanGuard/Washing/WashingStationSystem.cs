using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.Washing;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._VanGuard.Washing;

/// <summary>
/// Lets a person wash themselves or an item they are holding at a
/// <see cref="WashingStationComponent"/>: the wash wets the person and rinses contamination off.
/// </summary>
public sealed partial class WashingStationSystem : EntitySystem
{
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/bubbles.svg.192dpi.png"));

    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedWashingSystem _washing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    /// <summary>
    /// The looping faucet sound currently playing for each station, so an interrupted wash can stop
    /// it instead of leaving the tap running forever.
    /// </summary>
    private readonly Dictionary<EntityUid, EntityUid> _washStreams = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WashingStationComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WashingStationComponent, AfterInteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WashingStationComponent, WashingStationDoAfterEvent>(OnWashComplete);
        SubscribeLocalEvent<WashingStationComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnGetVerbs(Entity<WashingStationComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !HasEnoughWater(ent))
            return;

        var user = args.User;
        var station = ent;

        // Only mobs with body state can be washed.
        if (HasComp<WetnessComponent>(user))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Act = () => StartWash(station, user, user, selfWash: true),
                Icon = VerbIcon,
                Text = Loc.GetString("washing-station-verb"),
                Message = Loc.GetString("washing-station-verb-message"),
                DoContactInteraction = false,
            });
        }

        if (args.Using is { } held && HasComp<ContaminationComponent>(held))
        {
            var item = held;
            args.Verbs.Add(new InteractionVerb
            {
                Act = () => StartWash(station, user, item, selfWash: false),
                Icon = VerbIcon,
                Text = Loc.GetString("washing-station-verb-item"),
                Message = Loc.GetString("washing-station-verb-item-message"),
                DoContactInteraction = false,
            });
        }
    }

    /// <summary>
    /// Clicking a sink with a dirty item starts washing it, like scrubbing it under the tap.
    /// </summary>
    private void OnInteractUsing(Entity<WashingStationComponent> station, ref AfterInteractUsingEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        var item = args.Used;
        if (!HasComp<ContaminationComponent>(item))
            return;

        args.Handled = true;

        if (!HasEnoughWater(station))
        {
            _popup.PopupEntity(Loc.GetString("washing-station-dry"), args.User, args.User, PopupType.SmallCaution);
            return;
        }

        StartWash(station, args.User, item, selfWash: false);
    }

    private void StartWash(Entity<WashingStationComponent> station, EntityUid user, EntityUid target, bool selfWash)
    {
        var args = new DoAfterArgs(EntityManager,
            user,
            station.Comp.WashDelay,
            new WashingStationDoAfterEvent(),
            station,
            target: target,
            used: station)
        {
            NeedHand = selfWash,
            BreakOnDamage = true,
            BreakOnMove = true,
            MovementThreshold = 0.01f,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        // Only make a sound when the action actually starts, so a rejected duplicate or an
        // interrupted attempt cannot stack the splash on top of itself.
        if (!_doAfter.TryStartDoAfter(args))
            return;

        StopWashSound(station.Owner);

        if (_audio.PlayPvs(station.Comp.WashSound, station.Owner) is { } stream)
            _washStreams[station.Owner] = stream.Entity;
    }

    /// <summary>
    /// Stops the faucet. The wash do-after loops the tap sound, so cancelling the wash (moving away,
    /// taking damage) has to end it.
    /// </summary>
    private void StopWashSound(EntityUid station)
    {
        if (!_washStreams.Remove(station, out var stream))
            return;

        if (!TerminatingOrDeleted(stream))
            _audio.Stop(stream);
    }

    private void OnShutdown(Entity<WashingStationComponent> station, ref ComponentShutdown args)
    {
        StopWashSound(station.Owner);
    }

    private void OnWashComplete(Entity<WashingStationComponent> station, ref WashingStationDoAfterEvent args)
    {
        // Whether the wash finished or was interrupted, the tap must stop.
        StopWashSound(station.Owner);

        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        if (!TryConsumeWater(station))
        {
            _popup.PopupEntity(Loc.GetString("washing-station-dry"), args.User, args.User, PopupType.SmallCaution);
            return;
        }

        if (HasComp<WetnessComponent>(target))
        {
            _washing.Wash(target, station.Comp.Wetness, 1f);
            _popup.PopupEntity(Loc.GetString("washing-station-washed"), args.User, args.User);
        }
        else
        {
            _washing.Wash(target, 0f, 1f, washEquipment: false);
            _popup.PopupEntity(Loc.GetString("washing-station-item-washed"), args.User, args.User);
        }

        _audio.PlayPvs(station.Comp.WashCompleteSound, args.User);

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
