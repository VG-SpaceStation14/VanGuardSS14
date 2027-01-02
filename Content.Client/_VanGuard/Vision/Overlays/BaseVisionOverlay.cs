// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Vision.Overlays;

public abstract partial class BaseVisionOverlay : Overlay
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    private readonly HashSet<EntityUid> _activeViewers = [];

    protected IEntityManager EntityManager => _entityManager;

    public override bool RequestScreenTexture => true;
    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    private protected readonly ShaderInstance _shader;

    public BaseVisionOverlay(ShaderPrototype shader)
    {
        IoCManager.InjectDependencies(this);
        _shader = shader.InstanceUnique();
    }

    public void SetActiveViewers(IEnumerable<EntityUid> viewers)
    {
        _activeViewers.Clear();
        _activeViewers.UnionWith(viewers);
    }

    protected bool TryGetActiveViewer(in OverlayDrawArgs args, out EntityUid viewer)
    {
        viewer = default;
        if (_player.LocalSession?.AttachedEntity is not { } local || !_activeViewers.Contains(local))
            return false;

        viewer = local;
        return true;
    }

    protected virtual ShaderInstance GetShader(EntityUid viewer) => _shader;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
        => TryGetActiveViewer(args, out _);

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null || !TryGetActiveViewer(args, out var viewer))
            return;

        var worldHandle = args.WorldHandle;
        var viewport = args.WorldBounds;

        var shader = GetShader(viewer);
        shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);

        worldHandle.UseShader(shader);
        worldHandle.DrawRect(viewport, Color.White);
        worldHandle.UseShader(null);
    }
}
