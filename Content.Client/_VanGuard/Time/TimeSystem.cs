// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
﻿using Content.Shared._VanGuard.Time;

namespace Content.Client._VanGuard.Time;

public sealed partial class TimeSystem : SharedTimeSystem
{
    public override void Initialize()
    {
        base.Initialize();
        RaiseNetworkEvent(new RequestRoundDateEvent());
    }
}
