// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using System.Diagnostics.CodeAnalysis;
using Content.Client._VanGuard.Computers.RemoteControl;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Overlays;

// This overlay serves as the foundational post processing overlay.
// Ideally, for performance reasons, post processing designed to be present at all times, such as additive light blending or tonemapping, should be done as part of a single shader pass.
public sealed partial class CP14BasePostProcessOverlay : Overlay
{
    [Dependency] private IConfigurationManager _configManager = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private ILightManager _lightManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    public override bool RequestScreenTexture => true;
    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    private readonly ShaderInstance _basePostProcessShader;
    private static readonly ProtoId<ShaderPrototype> _basePostProcessShaderId = "BasePostProcess";

    private RemoteControlInterface? _remoteControl;

    public CP14BasePostProcessOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = -120;
        _basePostProcessShader = _prototypeManager.Index(_basePostProcessShaderId).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!_configManager.GetCVar(CCVars.PostProcess))
            return false;

        if (!TryGetRemoteControl(out var remoteControl)
            || !remoteControl.TryGetViewportEntity(args, out _, out var eyeComp))
            return false;

        if (!_lightManager.Enabled || !eyeComp.Eye.DrawLight)
            return false;

        return true;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        if (args.Viewport.Eye == null)
            return;

        var worldHandle = args.WorldHandle;
        var viewport = args.WorldBounds;

        _basePostProcessShader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _basePostProcessShader.SetParameter("LIGHT_TEXTURE", args.Viewport.LightRenderTarget.Texture);

        _basePostProcessShader.SetParameter("Zoom", args.Viewport.Eye.Zoom.X);

        worldHandle.UseShader(_basePostProcessShader);
        worldHandle.DrawRect(viewport, Color.White);
        worldHandle.UseShader(null);
    }

    private bool TryGetRemoteControl([NotNullWhen(true)] out RemoteControlInterface? remoteControl)
    {
        if (_remoteControl is { } current)
        {
            remoteControl = current;
            return true;
        }

        if (!_entityManager.TrySystem(out remoteControl))
            return false;

        _remoteControl = remoteControl;
        return true;
    }
}
