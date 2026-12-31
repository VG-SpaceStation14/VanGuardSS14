// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
﻿using Content.Shared.GameTicking.Events;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.Time;
using Robust.Shared.Configuration;
using Robust.Shared.Random;

namespace Content.Server._VanGuard.Time;

public sealed partial class TimeSystem : SharedTimeSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RequestRoundDateEvent>(OnRequestRoundDate);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStart);
    }

    /// <summary>
    /// When a client requests the authoritative round start date from the server, we answer.
    /// </summary>
    private void OnRequestRoundDate(RequestRoundDateEvent msg, EntitySessionEventArgs args) =>
        RaiseNetworkEvent(new RoundDateSetEvent(Date, ShiftStart), args.SenderSession);

    /// <summary>
    /// When a round starts, we update the round-start date and shift start time and broadcast them.
    /// </summary>
    private void OnRoundStart(RoundStartingEvent ev)
    {
        Date = DateTime.UtcNow.AddYears(500);

        var minHour = Math.Clamp(_cfg.GetCVar(StarlightCCVars.ShiftStartMinHour), 0, 23);
        var maxHour = Math.Clamp(_cfg.GetCVar(StarlightCCVars.ShiftStartMaxHour), minHour, 23);
        // Quarter-hour steps from the minimum up to the maximum itself, never past it.
        var steps = ((maxHour - minHour) * 4) + 1;
        ShiftStart = TimeSpan.FromHours(minHour) + TimeSpan.FromMinutes(_random.Next(steps) * 15);

        RaiseNetworkEvent(new RoundDateSetEvent(Date, ShiftStart));
    }
}
