using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VanGuard.Effects;

/// <summary>
/// Spawns short-lived physical spark entities. The spark prototype owns its
/// light, ignition and fade behaviour.
/// </summary>
public sealed partial class SparksSystem : EntitySystem
{
    private static readonly EntProtoId SparkPrototype = "ESEffectSparks";

    [Dependency] private INetManager _network = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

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

        var mapOrigin = _transforms.ToMapCoordinates(origin);
        if (minSpeed >= maxSpeed)
            minSpeed = maxSpeed;

        for (var i = 0; i < count; i++)
        {
            var spark = Spawn(SparkPrototype, mapOrigin);
            var direction = _random.NextAngle().ToVec() * _random.NextFloat(minSpeed, maxSpeed);
            _physics.SetLinearVelocity(spark, direction);
        }
    }
}
