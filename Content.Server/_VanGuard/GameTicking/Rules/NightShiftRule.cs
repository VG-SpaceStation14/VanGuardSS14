// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Server._VanGuard.GameTicking.Rules.Components;
using Content.Server._VanGuard.Light.NightShift;
using Content.Server.StationEvents.Components;
using Content.Shared.Station.Components;
using Content.Shared.StationEvents.Events;
using Content.Shared.GameTicking.Components;

namespace Content.Server._VanGuard.GameTicking.Rules;

/// <summary>
/// Forces the station's night shift for the duration of the event, see <see cref="NightShiftSystem"/>.
/// </summary>
public sealed partial class NightShiftRule : StationEventSystem<NightShiftRuleComponent>
{
    [Dependency] private NightShiftSystem _nightShift = default!;

    protected override void Started(Entity<NightShiftRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);

        if (!Station.TryGetRandomStation<StationEventEligibleComponent>(out var station))
            return;

        rule.Comp1.Station = station.Value.Owner;
        _nightShift.SetForced(station.Value.Owner, rule.Owner, true);
    }

    protected override void Ended(Entity<NightShiftRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);

        Release(rule);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<NightShiftRuleComponent> ent, ref ComponentShutdown args)
        => Release(ent);

    private void Release(Entity<NightShiftRuleComponent> ent)
    {
        if (ent.Comp.Station is not { } station)
            return;

        ent.Comp.Station = null;
        if (!TerminatingOrDeleted(station))
            _nightShift.SetForced(station, ent.Owner, false);
    }
}
