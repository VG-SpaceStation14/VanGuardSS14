using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._VanGuard.Lathe;

/// <summary>
/// Starts the reference lathe print loop when production starts and stops it when the lathe stops.
/// </summary>
public sealed partial class LathePrintSoundSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    private readonly AudioParams _loopParams = AudioParams.Default
        .WithLoop(true)
        .WithVolume(-6f)
        .WithMaxDistance(7f)
        .WithVariation(0.05f);

    public void Start(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        var sound = EnsureComp<LathePrintSoundComponent>(uid);
        if (sound.Stream != null)
            return;

        var stream = _audio.PlayPvs(sound.Sound, uid, _loopParams);
        sound.Stream = stream?.Entity;
    }

    public void Stop(EntityUid uid)
    {
        if (!TryComp<LathePrintSoundComponent>(uid, out var sound))
            return;

        _audio.Stop(sound.Stream);
        sound.Stream = null;
    }
}
