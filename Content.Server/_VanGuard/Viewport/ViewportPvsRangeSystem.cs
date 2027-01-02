using System;
using Content.Shared.CCVar;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Server._VanGuard.Viewport;

/// <summary>
/// Keeps the server PVS view square large enough for the widest client viewport.
/// VanGuard widens the viewport to 29 tiles, while upstream PVS defaults (designed for 21 tiles)
/// are too small once the client can see that far to the sides.
/// </summary>
public sealed partial class ViewportPvsRangeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    // Must match ViewportUIController.ViewportHeight on the client.
    private const float ViewportHeight = 15f;
    private const float PvsMargin = 2f;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, CCVars.ViewportMaximumWidth, OnViewportWidthChanged, true);
    }

    private void OnViewportWidthChanged(int width)
    {
        var required = GetRequiredPvsRange(width);
        RaiseToAtLeast(CVars.NetMaxUpdateRange, required);
        RaiseToAtLeast(CVars.NetPvsPriorityRange, required);
    }

    private void RaiseToAtLeast(CVarDef<float> cvar, float required)
    {
        if (_cfg.GetCVar(cvar) < required)
            _cfg.SetCVar(cvar, required);
    }

    /// <summary>
    /// Required PVS square side: covers the full diagonal of the widest viewport, plus a margin.
    /// </summary>
    internal static float GetRequiredPvsRange(int viewportWidth)
    {
        var width = MathF.Max(viewportWidth, 1);
        return MathF.Ceiling(MathF.Sqrt(width * width + ViewportHeight * ViewportHeight)) + PvsMargin;
    }
}
