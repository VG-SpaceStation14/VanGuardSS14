namespace Content.Shared._VanGuard.Softcrit;

/// <summary>
///     Raised on an entity that is about to whisper. A system can cancel it
///     to deny the whisper without affecting the upstream
///     <see cref="Content.Shared.Speech.SpeakAttemptEvent"/> gating for
///     normal speech. Used by the softcrit / hardcrit phase split so a
///     conscious softcrit mob can whisper while unconscious hardcrit
///     mobs cannot.
/// </summary>
public sealed class WhisperAttemptEvent : CancellableEntityEventArgs
{
    public EntityUid Uid { get; }

    public WhisperAttemptEvent(EntityUid uid)
    {
        Uid = uid;
    }
}
