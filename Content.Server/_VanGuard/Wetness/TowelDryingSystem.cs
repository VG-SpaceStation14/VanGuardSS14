using Content.Shared._VanGuard.Wetness;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Interaction;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Wetness;

/// <summary>
/// Lets absorbent items (towels, cloth) dry a wet person or creature off, like towelling yourself
/// down in the reference.
/// </summary>
public sealed partial class TowelDryingSystem : EntitySystem
{
    /// <summary>
    /// How many units of water the towel picks up per wipe, per unit of removed wetness.
    /// </summary>
    public const float WaterPerUnit = 4f;

    /// <summary>
    /// How long one wipe takes.
    /// </summary>
    public static readonly TimeSpan DryDelay = TimeSpan.FromSeconds(1);

    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    [Dependency] private SharedWetnessSystem _wetness = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WetnessComponent, InteractUsingEvent>(OnTowelUsed);
        SubscribeLocalEvent<WetnessComponent, TowelDryingDoAfterEvent>(OnDryingComplete);
    }

    /// <summary>
    /// Handled on the early interaction event instead of the after-interaction one: towels are
    /// clothing, clothing is edible in this codebase, and the eating handler runs on the
    /// after-interaction event and would swallow the wipe.
    /// </summary>
    private void OnTowelUsed(Entity<WetnessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!HasComp<AbsorbentComponent>(args.Used))
            return;

        if (ent.Comp.Level <= 0f)
            return;

        args.Handled = true;

        var doAfter = new DoAfterArgs(
            EntityManager,
            args.User,
            DryDelay,
            new TowelDryingDoAfterEvent(),
            eventTarget: ent.Owner,
            target: ent.Owner,
            used: args.Used)
        {
            NeedHand = true,
            BreakOnDamage = true,
            BreakOnMove = true,
            MovementThreshold = 0.01f,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnDryingComplete(Entity<WetnessComponent> ent, ref TowelDryingDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (args.Used is not { } towel)
            return;

        if (ent.Comp.Level <= 0f)
            return;

        if (!TryComp<AbsorbentComponent>(towel, out var absorbent))
            return;

        args.Handled = true;

        // A towel soaks up all the water, like mopping it off the floor.
        var dried = ent.Comp.Level;
        _wetness.SetWetness((ent.Owner, ent.Comp), 0f);

        if (_solutions.TryGetSolution(towel, absorbent.SolutionName, out var solution, out _) && solution != null)
            _solutions.TryAddReagent(solution.Value, WaterReagent, FixedPoint2.New(dried * WaterPerUnit), out _);

        _audio.PlayPredicted(absorbent.TransferSound, towel, args.User);
    }
}
