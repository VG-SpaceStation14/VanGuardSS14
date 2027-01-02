// Copyright (c) 2024-2026 Starlight
// Copyright (c) 2025 Moffstation
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
// Modular HUD origin: Moffstation (moff-station/moff-station-14), MIT; see Resources/Licenses/Moffstation-MIT.txt.
// Adapted to VanGuard.
using Robust.Shared.Utility;

namespace Content.Shared._VanGuard.Clothing.ModularHud.Extensions;

public static class EntitySystemExt
{
    public static void AssertOrLogError(this EntitySystem system, string message)
    {
        DebugTools.Assert(message);
        system.Log.Error(message);
    }

    public static T AssertOrLogError<T>(this EntitySystem system, string message, T ret)
    {
        system.AssertOrLogError(message);
        return ret;
    }
}
