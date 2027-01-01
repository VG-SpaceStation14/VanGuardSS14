// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared._VanGuard.Explosion.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._VanGuard.Explosion;

public sealed partial class SmokeCloudSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public readonly TileCells Smoke = new(0.5f, 0.9f);

    public readonly TileCells Foam = new(0.35f, 0.7f);

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new SmokeCloudOverlay());
        _overlays.AddOverlay(new FoamOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<SmokeCloudOverlay>();
        _overlays.RemoveOverlay<FoamOverlay>();
        Smoke.Clear();
        Foam.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        Smoke.BeginFrame();
        var smoke = EntityQueryEnumerator<SmokeCloudComponent, TransformComponent>();
        while (smoke.MoveNext(out var uid, out var cloud, out var xform))
        {
            Smoke.Mark(EntityManager, _appearance, _map, uid, xform, cloud.Density, cloud.Color);
        }

        Smoke.Step(frameTime);

        Foam.BeginFrame();
        var foam = EntityQueryEnumerator<FoamCloudComponent, TransformComponent>();
        while (foam.MoveNext(out var uid, out var cloud, out var xform))
        {
            Foam.Mark(EntityManager, _appearance, _map, uid, xform, 1f, cloud.Color);
        }

        Foam.Step(frameTime);
    }
}
