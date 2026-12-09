using Content.Shared._VanGuard.Wetness;
using Content.Shared.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Wetness;

/// <summary>
/// Dries wet entities out over time and puts out fires when an entity gets soaked.
/// </summary>
public sealed partial class WetnessSystem : SharedWetnessSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private FlammableSystem _flammable = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WetnessComponent>();

        while (query.MoveNext(out var uid, out var wetness))
        {
            if (wetness.Level <= 0f || now < wetness.NextDrying)
                continue;

            SetWetness((uid, wetness), wetness.Level - wetness.DryingRate * (float) DryingInterval.TotalSeconds);
        }
    }

    public override bool TryAddWetness(Entity<WetnessComponent?> ent, float amount)
    {
        if (!base.TryAddWetness(ent, amount))
            return false;

        if (IsSoakedEnoughToExtinguish(ent))
            Extinguish(ent.Owner);

        return true;
    }

    private void Extinguish(EntityUid uid)
    {
        if (!TryComp<FlammableComponent>(uid, out var flammable) || !flammable.OnFire)
            return;

        _flammable.TryExtinguish((uid, flammable));
    }
}
