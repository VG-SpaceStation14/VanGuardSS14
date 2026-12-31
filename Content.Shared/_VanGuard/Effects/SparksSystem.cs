using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Content.Shared._VanGuard.Particles;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VanGuard.Effects;

/// <summary>
/// Requests short-lived spark particles at a location. The server picks the timing and sound;
/// nearby clients render the bursts through the particle runtime.
/// </summary>
public sealed partial class SparksSystem : EntitySystem
{
    private static readonly ProtoId<ParticleEffectPrototype> SparkEffect = "VgSpark";

    [Dependency] private INetManager _network = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly SoundSpecifier SparkSound = new SoundCollectionSpecifier("sparks");

    public void DoSparks(
        EntityCoordinates origin,
        int minimum = 1,
        int maximum = 3,
        float minSpeed = 1f,
        float maxSpeed = 4f,
        bool withSound = true)
    {
        if (_network.IsClient)
            return;

        var count = _random.Next(minimum, maximum + 1);
        if (count < 1)
            return;

        if (withSound)
            _audio.PlayPvs(SparkSound, origin);

        var mapOrigin = _transforms.ToMapCoordinates(origin);
        // Keep the caller's speed range; the client particle runtime picks the per-spark velocity.
        if (minSpeed >= maxSpeed)
        {
            minSpeed = maxSpeed;
        }

        RaiseNetworkEvent(
            new SpawnParticleEffectEvent(SparkEffect, mapOrigin, count, minSpeed, maxSpeed),
            Filter.Pvs(mapOrigin, 1.5f));
    }
}
