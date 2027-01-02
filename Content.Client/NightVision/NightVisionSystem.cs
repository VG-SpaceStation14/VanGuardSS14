using Content.Client.Overlays;
using Content.Shared.GameTicking;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Content.Shared.StatusEffectNew;
// VG-Tweak Start
using Robust.Client.GameObjects;
// VG-Tweak End
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
// VG-Tweak Start
using Robust.Shared.Prototypes;
// VG-Tweak End

namespace Content.Client.NightVision;

/// <inheritdoc/>
public sealed partial class NightVisionSystem : SharedNightVisionSystem
{
    [Dependency] private IOverlayManager _overlayMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    // VG-Tweak Start
    [Dependency] private TransformSystem _xformSys = default!;
    // VG-Tweak End

    private NightVisionOverlay _overlay = default!;
    // VG-Tweak Start
    private EntityUid? _effect;
    private EntProtoId? _effectId;
    // VG-Tweak End

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new NightVisionOverlay();
    }

    [SubscribeLocalEvent]
    private void OnPlayerAttached(LocalPlayerAttachedEvent args)
    {
        RefreshOverlay(args.Entity);
    }

    [SubscribeLocalEvent]
    private void OnPlayerDetached(LocalPlayerDetachedEvent args)
    {
        Deactivate(_player.LocalEntity);
    }

    [SubscribeLocalEvent]
    private void OnHandleState(Entity<NightVisionComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshOverlay(ent);
    }

    [SubscribeLocalEvent]
    private void OnCompEquip(Entity<NightVisionComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (!ent.Comp.RelayOverlay)
            return;

        RefreshOverlay(args.Target);
    }

    [SubscribeLocalEvent]
    private void OnCompEquip(Entity<NightVisionComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (!ent.Comp.RelayOverlay)
            return;

        RefreshOverlay(args.Target);
    }

    [SubscribeNetworkEvent]
    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        var localPlayer = _player.LocalSession?.AttachedEntity;
        if (localPlayer != null)
            Deactivate(localPlayer.Value);
    }

    private void Update(EntityUid entity, List<Entity<NightVisionComponent>> entities)
    {
        if (entity != _player.LocalSession?.AttachedEntity)
            return;

        // Find the component with the lowest noise.
        NightVisionComponent? nvision = null;
        var bestNoise = float.MaxValue;
        foreach (var ent in entities)
        {
            if (!ent.Comp.Enabled)
                continue;

            if (ent.Comp.RelayOverlay == (ent.Owner == entity))
                continue;

            if (ent.Comp.Prioritized)
            {
                nvision = ent.Comp;
                break;
            }

            var noise = ent.Comp.NoiseAmount * ent.Comp.NoiseMultiplier;
            if (noise < bestNoise)
            {
                nvision = ent.Comp;
                bestNoise = noise;
            }
        }

        // There is no active night vision components, so we disable the overlay.
        if (nvision == null)
        {
            Deactivate(entity);
            return;
        }

        // VG-Tweak Start
        _overlay.SetShader(nvision.Shader);
        _overlay.SetParameters(nvision.OverlayColor, nvision.LightingColor, nvision.NoiseAmount, nvision.NoiseMultiplier);
        UpdateEffect(entity, nvision);
        // VG-Tweak End

        if (!_overlayMan.HasOverlay<NightVisionOverlay>())
            _overlayMan.AddOverlay(_overlay);
    }

    private void Deactivate(EntityUid? ent)
    {
        if (ent != _player.LocalSession?.AttachedEntity)
            return;

        _overlayMan.RemoveOverlay(_overlay);

        // VG-Tweak Start
        if (_effect is { } effect)
        {
            Del(effect);
            _effect = null;
            _effectId = null;
        }
        // VG-Tweak End
    }

    // VG-Tweak Start
    private void UpdateEffect(EntityUid viewer, NightVisionComponent nvision)
    {
        if (_effectId == nvision.EffectPrototype && _effect != null)
            return;

        if (_effect is { } oldEffect)
        {
            Del(oldEffect);
            _effect = null;
            _effectId = null;
        }

        if (nvision.EffectPrototype is not { } effectId)
            return;

        var effect = SpawnAttachedTo(effectId, Transform(viewer).Coordinates);
        _xformSys.SetParent(effect, viewer);
        _effect = effect;
        _effectId = effectId;
    }
    // VG-Tweak End

    protected override void RefreshOverlay(EntityUid target)
    {
        if (target != _player.LocalSession?.AttachedEntity)
            return;

        var ev = new RefreshNightVisionEvent();
        RaiseLocalEvent(target, ref ev);

        if (ev.Entities.Count > 0)
            Update(target, ev.Entities);
        else
            Deactivate(target);
    }
}
