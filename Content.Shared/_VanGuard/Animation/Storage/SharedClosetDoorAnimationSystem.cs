namespace Content.Shared._VanGuard.Animation.Storage;

/// <summary>
/// Starts the client-side closet door swing. The server broadcasts the start to every client in PVS, while
/// a client that predicts the storage open/close plays the swing immediately.
/// </summary>
public abstract partial class SharedClosetDoorAnimationSystem : EntitySystem
{
    /// <summary>
    /// Requests a door swing for <paramref name="closet"/>. Safe to call on both sides: the server broadcasts
    /// the start, the predicting client handles it locally and ignores the server echo.
    /// </summary>
    public void Play(EntityUid closet, bool opening)
    {
        if (TerminatingOrDeleted(closet) || EntityManager.IsQueuedForDeletion(closet))
            return;

        if (!TryComp<ClosetDoorAnimationComponent>(closet, out var door) || !door.Enabled || door.Duration <= 0f)
            return;

        Send(new ClosetDoorSwingEvent(GetNetEntity(closet), opening));
    }

    /// <summary>
    /// Delivers the event to the local client or broadcasts it from the server.
    /// </summary>
    protected abstract void Send(ClosetDoorSwingEvent ev);
}
