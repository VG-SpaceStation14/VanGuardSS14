using Content.Shared._VanGuard.Wetness;
using Content.Shared.Audio;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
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
    /// How much wetness one wipe removes.
    /// </summary>
    public const float DryPerUse = 0.25f;

    /// <summary>
    /// How many units of water the towel picks up per wipe, per unit of removed wetness.
    /// </summary>
    public const float WaterPerUnit = 4f;

    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    [Dependency] private SharedWetnessSystem _wetness = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WetnessComponent, AfterInteractUsingEvent>(OnTowelUsed);
    }

    private void OnTowelUsed(Entity<WetnessComponent> ent, ref AfterInteractUsingEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (!TryComp<AbsorbentComponent>(args.Used, out var absorbent))
            return;

        if (ent.Comp.Level <= 0f)
            return;

        args.Handled = true;

        var dried = MathF.Min(ent.Comp.Level, DryPerUse);
        _wetness.SetWetness((ent.Owner, ent.Comp), ent.Comp.Level - dried);

        if (_solutions.TryGetSolution(args.Used, absorbent.SolutionName, out var solution, out _) && solution != null)
            _solutions.TryAddReagent(solution.Value, WaterReagent, FixedPoint2.New(dried * WaterPerUnit), out _);

        _audio.PlayPredicted(absorbent.TransferSound, args.Used, args.User);
    }
}
