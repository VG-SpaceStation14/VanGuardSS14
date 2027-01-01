// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared._VanGuard.VFX;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.VFX;

public sealed partial class GlitchingEffectSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayMan = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;

    private GlitchingEffectOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GlitchingEffectComponent, ComponentInit>(OnGlitchInit);
        SubscribeLocalEvent<GlitchingEffectComponent, ComponentShutdown>(OnGlitchShutdown);
        SubscribeLocalEvent<GlitchingEffectComponent, LocalPlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<GlitchingEffectComponent, LocalPlayerDetachedEvent>(OnPlayerDetached);

        _overlay = new();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_player.LocalEntity is not { } viewer
            || !_entMan.TryGetComponent<GlitchingEffectComponent>(viewer, out var glitch)
            || (glitch.Animated && (_timing.CurTime > glitch.FinishAt || _timing.CurTime < glitch.StartAt)))
            return;

        if (!glitch.Animated)
        {
            glitch.Intensity = 1f;
            return;
        }

        var animDuration = glitch.FinishAt - glitch.StartAt;
        if (animDuration <= TimeSpan.Zero)
        {
            glitch.Intensity = 0f;
            return;
        }

        var rampPct = glitch.RampDuration / animDuration;
        var t = (_timing.CurTime - glitch.StartAt) / animDuration;

        if (t < rampPct)
            glitch.Intensity = (float) (t / rampPct);
        else if (t > 1 - rampPct)
            glitch.Intensity = (float) ((1.0f - t) / rampPct);
        else
            glitch.Intensity = 1f;
    }

    private void OnGlitchInit(Entity<GlitchingEffectComponent> ent, ref ComponentInit args)
        => UpdateOverlayRegistration();

    private void OnGlitchShutdown(Entity<GlitchingEffectComponent> ent, ref ComponentShutdown args)
        => UpdateOverlayRegistration(ent.Owner);

    private void OnPlayerAttached(Entity<GlitchingEffectComponent> ent, ref LocalPlayerAttachedEvent args)
        => UpdateOverlayRegistration();

    private void OnPlayerDetached(Entity<GlitchingEffectComponent> ent, ref LocalPlayerDetachedEvent args)
        => UpdateOverlayRegistration(ent.Owner);

    private void UpdateOverlayRegistration(EntityUid? excludedEntity = null)
    {
        var localHasGlitch = _player.LocalEntity is { } local
            && local != excludedEntity
            && HasComp<GlitchingEffectComponent>(local);

        if (localHasGlitch)
            _overlayMan.AddOverlay(_overlay);
        else
            _overlayMan.RemoveOverlay(_overlay);
    }
}
