// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.AlertLevel;
using Content.Shared._VanGuard.Light;
using Content.Shared.Light.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Light.EntitySystems;

public sealed partial class PoweredLightSystem
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    [SubscribeLocalEvent]
    private void OnAlertLevelChanged(ref AlertLevelChangedEvent args)
    {
        if (!_prototypeManager.TryIndex(args.AlertLevel, out AlertLevelPrototype? level))
            return;

        var query = EntityQueryEnumerator<PoweredLightComponent>();
        while (query.MoveNext(out var uid, out var light))
        {
            if (!TryComp<StationMemberComponent>(Transform(uid).GridUid, out var stationMember)
                || stationMember.Station != args.Station)
                continue;

            if (!level.DimmedLightMultiplier.HasValue)
            {
                RemComp<AlertLevelDimmedLightComponent>(uid);
                UpdateLight(uid, light);
                continue;
            }

            var dimming = EnsureComp<AlertLevelDimmedLightComponent>(uid);
            dimming.LightEnergyMultiplier = level.DimmedLightMultiplier.Value;
            Dirty(uid, dimming);
            UpdateLight(uid, light);
        }
    }
}
