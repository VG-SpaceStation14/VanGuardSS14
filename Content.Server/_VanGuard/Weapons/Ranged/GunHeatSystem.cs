// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Server.Atmos.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._VanGuard.Weapons.Ranged.Components;
using Content.Shared._VanGuard.Weapons.Ranged.Systems;
using Content.Shared.Atmos;
using Content.Shared.Temperature;
using Content.Shared.Temperature.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._VanGuard.Weapons.Ranged;

public sealed partial class GunHeatSystem : SharedGunHeatSystem
{
    [Dependency] private TemperatureSystem _temperature = default!;

    private static readonly TimeSpan PassiveCoolingInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextPassiveCooling;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<GunHeatComponent> ent, ref MapInitEvent _)
    {
        var temperature = EnsureComp<TemperatureComponent>(ent);
        EnsureComp<AtmosExposedComponent>(ent);

        // SharedTemperatureSystem normally calculates this on MapInit; fall back
        // to the same mass/specific-heat formula if this handler runs first.
        var heatCapacity = temperature.HeatCapacity;
        if (heatCapacity <= 0f)
        {
            var mass = CompOrNull<PhysicsComponent>(ent)?.FixturesMass ?? 1f;
            heatCapacity = mass * temperature.SpecificHeat;
        }

        ent.Comp.TemperaturePerShot = heatCapacity > 0f ? ent.Comp.HeatPerShot / heatCapacity : 0f;
        Sync(ent, temperature.Temperature, force: true);
    }

    protected override void AddShotHeat(Entity<GunHeatComponent> ent, int shots)
    {
        if (!TryComp<TemperatureComponent>(ent, out var temperature))
            return;

        _temperature.ChangeHeat((ent.Owner, temperature), ent.Comp.HeatPerShot * shots, ignoreHeatResistance: true);
    }

    protected override void SyncShotTemperature(Entity<GunHeatComponent> ent)
    {
        if (TryComp<TemperatureComponent>(ent, out var temperature))
            ent.Comp.Temperature = temperature.Temperature;
    }

    [SubscribeLocalEvent]
    private void OnTemperatureChange(Entity<GunHeatComponent> ent, ref TemperatureChangedEvent args)
        => Sync(ent, args.CurrentTemperature);

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<GunHeatComponent> ent, ref ComponentShutdown args)
    {
    }

    private void Sync(Entity<GunHeatComponent> ent, float temperature, bool force = false)
    {
        if (!force && MathF.Abs(temperature - ent.Comp.Temperature) < 0.1f)
            return;

        ent.Comp.Temperature = temperature;
        Dirty(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (Timing.CurTime < _nextPassiveCooling)
            return;

        _nextPassiveCooling = Timing.CurTime + PassiveCoolingInterval;

        // The atmosphere cools guns through TemperatureComponent; this keeps
        // them from staying hot forever in vacuum.
        var query = EntityQueryEnumerator<GunHeatComponent, TemperatureComponent>();
        while (query.MoveNext(out var uid, out var heat, out var temperature))
        {
            var excess = temperature.Temperature - Atmospherics.T20C;
            if (excess <= 0.5f)
                continue;

            var seconds = (float) PassiveCoolingInterval.TotalSeconds;
            var heatLoss = MathF.Min(
                excess * heat.PassiveCooling * seconds,
                excess * temperature.HeatCapacity);
            _temperature.ChangeHeat((uid, temperature), -heatLoss, ignoreHeatResistance: true);
        }
    }
}
