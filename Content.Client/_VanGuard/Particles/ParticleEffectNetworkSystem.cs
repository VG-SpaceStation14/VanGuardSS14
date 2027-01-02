using Content.Shared._VanGuard.Particles;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Client._VanGuard.Particles;

/// <summary>
/// Spawns client-side particle bursts requested by the server.
/// </summary>
public sealed partial class ParticleEffectNetworkSystem : EntitySystem
{
    [Dependency] private ParticleSystem _particles = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SpawnParticleEffectEvent>(OnSpawnParticleEffects);
    }

    private void OnSpawnParticleEffects(SpawnParticleEffectEvent args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var overrides = new ParticleRuntimeOverrides
            {
                Speed = _random.NextFloat(args.MinSpeed, args.MaxSpeed),
                SpeedVariance = 0f,
            };
            _particles.CreateParticle(args.Effect, args.Coordinates, null, overrides);
        }
    }
}
