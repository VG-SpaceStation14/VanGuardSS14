#nullable enable
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Removes the components that make test mobs take pressure, suffocation and temperature damage
///     in the vacuum test map. Medical tests exercise anatomy, healing and surgery, not
///     environmental survival; without this, exact damage and bleeding assertions depend on how
///     many ticks the CI machine managed to schedule while the test was waiting.
/// </summary>
internal static class MedicalTestEnvironment
{
    public static void DisableEnvironmentalDamage(this IEntityManager entManager, EntityUid mob)
    {
        entManager.RemoveComponent<RespiratorComponent>(mob);
        entManager.RemoveComponent<BarotraumaComponent>(mob);
        entManager.RemoveComponent<TemperatureDamageComponent>(mob);
    }
}
