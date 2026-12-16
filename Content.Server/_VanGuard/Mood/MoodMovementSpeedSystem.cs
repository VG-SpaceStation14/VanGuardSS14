using Content.Shared._VanGuard.Mood;
using Content.Shared.Movement.Systems;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     Applies the small band-defined movement modifier. This is deliberately a separate
///     consequence system: the mood core never touches movement, and removing this system
///     leaves mood fully functional as a purely informational feature.
/// </summary>
public sealed partial class MoodMovementSpeedSystem : EntitySystem
{
    [Dependency] private MoodSystem _mood = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MoodComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
        SubscribeLocalEvent<MoodBandChangedEvent>(OnBandChanged);
    }

    private void OnRefreshMovementSpeed(
        Entity<MoodComponent> entity,
        ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!_mood.TryGetCurrentBand(entity, out var band) || band == null)
            return;

        args.ModifySpeed(band.WalkSpeedModifier, band.SprintSpeedModifier);
    }

    private void OnBandChanged(MoodBandChangedEvent args)
    {
        _movement.RefreshMovementSpeedModifiers(args.Target);
    }
}
