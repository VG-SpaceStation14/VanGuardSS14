// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared._VanGuard.Trail;
using Content.Shared.Ghost.Components;

namespace Content.Client._VanGuard.Trail;

/// <summary>
/// Gives observer ghosts a subtle default trail. StarLight normally drives trail
/// settings from ghost themes; VanGuard has no ghost-theme system, so this keeps
/// the ported trail renderer usable for the observer entities that exist here.
/// </summary>
public sealed partial class GhostTrailSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GhostComponent, ComponentInit>(OnGhostInit);
    }

    private void OnGhostInit(Entity<GhostComponent> ent, ref ComponentInit args)
    {
        var trail = EnsureComp<TrailComponent>(ent);
        trail.TrailColor = Color.FromHex("#FFFFFF55");
        trail.FadeColor = Color.Transparent;
        trail.MaxPoints = 24;
        trail.MinDistance = 0.18f;
        trail.LineWidth = 0.28f;
        trail.DecayDelay = 0.35f;
        trail.DecayInterval = 0.04f;
    }
}
