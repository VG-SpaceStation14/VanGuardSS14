// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared._VanGuard.VFX;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.VFX;

public sealed partial class GlitchingEffectOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> ShaderProto = "GlitchingEffect";

    [Dependency] private IPrototypeManager _protoMan = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override bool RequestScreenTexture => true;
    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    private readonly ShaderInstance _shader;

    public GlitchingEffectOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = -10;
        _shader = _protoMan.Index(ShaderProto).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } viewer
            || !_entMan.TryGetComponent<GlitchingEffectComponent>(viewer, out var glitch)
            || (glitch.Animated && (_timing.CurTime > glitch.FinishAt || _timing.CurTime < glitch.StartAt)))
            return false;

        return true;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } viewer
            || !_entMan.TryGetComponent<GlitchingEffectComponent>(viewer, out var glitch)
            || ScreenTexture == null)
            return;

        if (_entMan.TryGetComponent<EyeComponent>(viewer, out var eye))
            _shader.SetParameter("Zoom", eye.Zoom.X);

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("maxSteps", (int) (30 * glitch.Intensity));
        _shader.SetParameter("vignettePower", 1.3f * glitch.Intensity);

        var worldHandle = args.WorldHandle;
        worldHandle.UseShader(_shader);
        worldHandle.DrawRect(args.WorldBounds, Color.White);
        worldHandle.UseShader(null);
    }
}
