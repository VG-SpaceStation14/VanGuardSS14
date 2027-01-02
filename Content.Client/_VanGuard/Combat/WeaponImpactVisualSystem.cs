// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using System.Linq;
using System.Numerics;
using Content.Client.DisplacementMap;
using Content.Shared._VanGuard.Combat;
using Content.Shared.DisplacementMap;
using Content.Shared._VanGuard.Sparks.Components;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Client._VanGuard.Combat;

/// <summary>
/// Renders StarLight-style impact visuals: a short target-coloured impact flash,
/// a bullet hole on non-mob targets and an optional impact-spark sprite. This is
/// deliberately server-driven and does not import hitscan prediction or gun logic.
/// </summary>
public sealed partial class WeaponImpactVisualSystem : EntitySystem
{
    private static readonly EntProtoId ImpactProto = "ImpactEffect";
    private static readonly EntProtoId BulletHoleProto = "BulletHoleEffect";
    private static readonly EntProtoId SparksProto = "ImpactSparksEffect";
    private static readonly ProtoId<DisplacementDataPrototype> DisplacementId = "ImpactDisplacement";

    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private DisplacementDataPrototype _displacementEffect = default!;

    public override void Initialize()
    {
        base.Initialize();
        _displacementEffect = _proto.Index(DisplacementId);
    }

    [SubscribeNetworkEvent]
    private void OnImpact(WeaponImpactVisualEvent ev)
    {
        if (!TryGetEntity(ev.Target, out var target))
            return;

        var coords = GetCoordinates(ev.Coordinates);
        var targetUid = target.Value;

        RenderDisplacement(targetUid, coords, ev.Angle);

        if (!HasComp<MobStateComponent>(targetUid))
        {
            var direction = ev.Angle.ToVec().Normalized();
            var tangent = new Vector2(-direction.Y, direction.X);
            var holeCoords = coords.Offset(
                tangent * _random.NextFloat(-0.35f, 0.35f) +
                direction * _random.NextFloat(-0.08f, 0.08f));
            var hole = Spawn(BulletHoleProto, holeCoords);
            _transform.SetWorldRotation(hole, ev.Angle + Angle.FromDegrees(90f + _random.NextFloat(-25f, 25f)));
        }

        if (HasComp<ESSparkOnHitComponent>(targetUid))
            Spawn(SparksProto, coords);
    }

    private void RenderDisplacement(EntityUid target, EntityCoordinates coords, Angle angle)
    {
        if (!TryComp<SpriteComponent>(target, out var targetSprite))
            return;

        if (!targetSprite.AllLayers.TryFirstOrDefault(x => (x.ActualRsi ?? x.Rsi) != null && x.RsiState != null, out var layer))
            return;

        if (layer.PixelSize.X != 32 || layer.PixelSize.Y != 32)
            return;

        var ent = Spawn(ImpactProto, coords);
        if (!TryComp<SpriteComponent>(ent, out var impactSprite))
            return;

        var xform = Transform(ent);
        var targetWorldRot = angle + _transform.GetWorldRotation(target);
        var delta = targetWorldRot - _transform.GetWorldRotation(xform);
        _transform.SetLocalRotationNoLerp(ent, xform.LocalRotation + delta, xform);

        _sprite.LayerSetRsi((ent, impactSprite), "unshaded", (layer.ActualRsi ?? layer.Rsi)!);
        _sprite.LayerSetRsiState((ent, impactSprite), "unshaded", layer.RsiState!);
        impactSprite["unshaded"].Color = layer.Color;
        impactSprite["unshaded"].Scale = layer.Scale;
        impactSprite["unshaded"].Visible = true;
        _displacement.TryAddDisplacement(_displacementEffect.Displacement, (ent, impactSprite), 0, "unshaded", out _);
    }
}
