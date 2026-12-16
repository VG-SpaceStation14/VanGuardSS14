using Content.Shared.Alert;

namespace Content.Shared._VanGuard.Mood;

/// <summary>
///     Raised when the band changes, and once on initialization after the baseline band is
///     resolved. This is the event consequence systems should subscribe to.
/// </summary>
public sealed class MoodBandChangedEvent : EntityEventArgs
{
    public readonly EntityUid Target;
    public readonly int OldBand;
    public readonly int NewBand;

    public MoodBandChangedEvent(EntityUid target, int oldBand, int newBand)
    {
        Target = target;
        OldBand = oldBand;
        NewBand = newBand;
    }
}

/// <summary>
///     Requests all factor systems on the entity to re-evaluate the conditions they represent.
/// </summary>
public sealed class MoodReevaluateEvent : EntityEventArgs
{
    public readonly EntityUid Target;

    public MoodReevaluateEvent(EntityUid target)
    {
        Target = target;
    }
}

/// <summary>
///     Raised when the player clicks the mood alert. The handler prints the current mood
///     breakdown to that player's chat.
/// </summary>
public sealed partial class ShowMoodDetailsEvent : BaseAlertEvent;
