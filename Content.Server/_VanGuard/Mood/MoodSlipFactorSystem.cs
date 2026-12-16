using Content.Shared._VanGuard.Mood;
using Content.Shared.Slippery;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     A short negative factor after a slip. The event is already raised by the existing
///     slippery system; no change to that system is required.
/// </summary>
public sealed partial class MoodSlipFactorSystem : EntitySystem
{
    [Dependency] private MoodSystem _mood = default!;

    private static readonly ProtoId<MoodEffectPrototype> SlipEffect = "VGMoodSlipped";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SlipperyComponent, SlipEvent>(OnSlip);
    }

    private void OnSlip(Entity<SlipperyComponent> entity, ref SlipEvent args)
    {
        _mood.TryAddEffect(args.Slipped, SlipEffect);
    }
}
