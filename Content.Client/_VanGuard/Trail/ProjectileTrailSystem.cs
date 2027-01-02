// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Projectiles;
using Content.Shared._VanGuard.Trail;

namespace Content.Client._VanGuard.Trail;

/// <summary>
/// Gives physical projectiles a short fading trail. StarLight achieves its
/// bullet streak through the hitscan visual path; this keeps the effect usable
/// for VanGuard's ballistic projectiles without importing gun mechanics.
/// </summary>
public sealed partial class ProjectileTrailSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ProjectileComponent, ComponentStartup>(OnProjectileStartup);
    }

    private void OnProjectileStartup(Entity<ProjectileComponent> ent, ref ComponentStartup args)
    {
        var trail = EnsureComp<TrailComponent>(ent);
        trail.TrailColor = Color.FromHex("#FFFFFFAA");
        trail.FadeColor = Color.Transparent;
        trail.MaxPoints = 8;
        trail.MinDistance = 0.12f;
        trail.LineWidth = 0.12f;
        trail.DecayDelay = 0.04f;
        trail.DecayInterval = 0.01f;
        trail.Mode = TrailMode.SpriteGhost;
        trail.SkipSamples = 0;
    }
}
