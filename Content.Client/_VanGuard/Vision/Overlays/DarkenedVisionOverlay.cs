// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared._VanGuard.Eye;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Vision.Overlays;

public sealed partial class DarkenedVisionOverlay : Overlay
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IEntityManager _entityManager = default!;

    public override bool RequestScreenTexture => true;
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private readonly ShaderInstance _circleMaskShader;
    private static readonly ProtoId<ShaderPrototype> _circleMaskShaderId = "CircleMask";

    public DarkenedVisionOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = -60;
        _circleMaskShader = _prototypeManager.Index(_circleMaskShaderId).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } viewer
            || !_entityManager.TryGetComponent(viewer, out DarkenedVisionComponent? darkened))
            return false;

        return darkened.Strength < darkened.BlindTreshold && darkened.Strength > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null || _player.LocalEntity is not { } viewer
            || !_entityManager.TryGetComponent(viewer, out DarkenedVisionComponent? darkened))
            return;

        if (_entityManager.TryGetComponent<EyeComponent>(viewer, out var eye))
            _circleMaskShader.SetParameter("Zoom", eye.Zoom.X);

        _circleMaskShader.SetParameter("CirclePow", 1f);
        _circleMaskShader.SetParameter("CircleRadius", (10 - darkened.Strength) * 32f);

        var worldHandle = args.WorldHandle;
        var viewport = args.WorldBounds;
        worldHandle.UseShader(_circleMaskShader);
        worldHandle.DrawRect(viewport, Color.White);
        worldHandle.UseShader(null);
    }
}
