// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using System.Linq;
using Content.Client._VanGuard.Vision.Overlays;
using Content.Shared._VanGuard.Vision;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Vision;

public sealed partial class ThermalVisionSystem : SharedThermalVisionSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlayMan = default!;
    [Dependency] private TransformSystem _xformSys = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    private ThermalVisionEntityHighlightOverlay _throughWallsOverlay = default!;
    private ThermalVisionOverlay _overlay = default!;
    private readonly Dictionary<EntityUid, EntityUid> _effects = [];

    private const string ThermalVisionShader = "FutureThermalVisionScreenShader";
    private const string BrightnessShader = "BrightnessShader";
    private const string AlternativeThermalVisionShader = "FutureThermalVisionScreenShaderHalfAlpha";

    protected override bool IsPredict() => !_timing.IsFirstTimePredicted;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ThermalVisionComponent, LocalPlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<ThermalVisionComponent, LocalPlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<ThermalVisionComponent, AfterAutoHandleStateEvent>(OnAutoHandleEvent);

        _throughWallsOverlay = new(_prototypeManager.Index<ShaderPrototype>(BrightnessShader));
        _overlay = new(
            _prototypeManager.Index<ShaderPrototype>(ThermalVisionShader),
            _prototypeManager.Index<ShaderPrototype>(AlternativeThermalVisionShader));
    }

    public override void Shutdown()
    {
        if (_throughWallsOverlay is { } throughWallsOverlay)
            _overlayMan.RemoveOverlay(throughWallsOverlay);
        if (_overlay is { } overlay)
            _overlayMan.RemoveOverlay(overlay);

        foreach (var effect in _effects.Values)
            Del(effect);

        _effects.Clear();
        base.Shutdown();
    }

    private void OnAutoHandleEvent(Entity<ThermalVisionComponent> ent, ref AfterAutoHandleStateEvent args)
        => UpdateVision();

    private void OnPlayerAttached(Entity<ThermalVisionComponent> ent, ref LocalPlayerAttachedEvent args)
        => UpdateVision();

    private void OnPlayerDetached(Entity<ThermalVisionComponent> ent, ref LocalPlayerDetachedEvent args)
        => UpdateVision(ent.Owner);

    protected override void ToggleOn(Entity<ThermalVisionComponent> ent)
        => UpdateVision();

    protected override void ToggleOff(Entity<ThermalVisionComponent> ent)
        => UpdateVision(ent.Owner);

    private void UpdateVision(EntityUid? excludedEntity = null)
    {
        var viewers = new HashSet<EntityUid>();
        if (_player.LocalSession?.AttachedEntity is { } local
            && local != excludedEntity
            && TryComp<ThermalVisionComponent>(local, out var vision)
            && vision.Active)
        {
            viewers.Add(local);
        }

        _overlay.SetActiveViewers(viewers);
        _throughWallsOverlay.SetActiveViewers(viewers);

        if (viewers.Count > 0)
        {
            _overlayMan.AddOverlay(_throughWallsOverlay);
            _overlayMan.AddOverlay(_overlay);
        }
        else
        {
            _overlayMan.RemoveOverlay(_throughWallsOverlay);
            _overlayMan.RemoveOverlay(_overlay);
        }

        foreach (var viewer in _effects.Keys.Where(viewer => !viewers.Contains(viewer)).ToArray())
        {
            Del(_effects[viewer]);
            _effects.Remove(viewer);
        }

        foreach (var viewer in viewers)
        {
            if (_effects.ContainsKey(viewer) || !TryComp<ThermalVisionComponent>(viewer, out var thermalVision))
                continue;

            var effect = SpawnAttachedTo(thermalVision.EffectPrototype, Transform(viewer).Coordinates);
            _xformSys.SetParent(effect, viewer);
            _effects.Add(viewer, effect);
        }
    }
}
