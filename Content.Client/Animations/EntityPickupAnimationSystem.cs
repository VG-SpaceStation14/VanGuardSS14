using System.Numerics;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
// VG-Tweak Start
using Robust.Client.Graphics;
// VG-Tweak End
using Robust.Shared.Animations;
using Robust.Shared.Map;
// VG-Tweak Start
using Robust.Shared.Random;
// VG-Tweak End
using Robust.Shared.Spawners;
using static Robust.Client.Animations.AnimationTrackProperty;
// VG-Tweak Start
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;
// VG-Tweak End

namespace Content.Client.Animations;

/// <summary>
///     System that handles animating an entity that a player has picked up.
/// </summary>
public sealed partial class EntityPickupAnimationSystem : EntitySystem
{
    [Dependency] private AnimationPlayerSystem _animations = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    // VG-Tweak Start
    [Dependency] private IRobustRandom _random = default!;
    // VG-Tweak End
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EntityPickupAnimationComponent, AnimationCompletedEvent>(OnEntityPickupAnimationCompleted);
    }

    private void OnEntityPickupAnimationCompleted(EntityUid uid, EntityPickupAnimationComponent component, AnimationCompletedEvent args)
    {
        Del(uid);
    }

    /// <summary>
    ///     Animates a clone of an entity moving from one point to another before
    ///     being deleted.
    ///     Used when the player picks up an entity.
    /// </summary>
    // VG-Tweak Start
    public EntityUid? AnimateEntityPickup(
        EntityUid uid,
        EntityCoordinates initial,
        Vector2 final,
        Angle initialAngle,
        bool sameTile = false)
    // VG-Tweak End
    {
        if (Deleted(uid) || !initial.IsValid(EntityManager))
            return null;

        var metadata = MetaData(uid);

        if (IsPaused(uid, metadata))
            return null;

        if (!TryComp(uid, out SpriteComponent? sprite0))
        {
            Log.Error("Entity ({0}) couldn't be animated for pickup since it doesn't have a {1}!", metadata.EntityName, nameof(SpriteComponent));
            return null;
        }

        // VG-Tweak Start
        // A same-tile move has no travel distance of its own. Lift the copy and jitter it sideways so
        // that picking an item up from under the player still reads as a movement.
        const float duration = 0.3f;
        if (sameTile)
        {
            var xOffset = _random.NextFloat(-6f, 6f) / EyeManager.PixelsPerMeter;
            initial = initial.Offset(new Vector2(xOffset, 0f));
            final += new Vector2(0f, 10f / EyeManager.PixelsPerMeter);
        }
        // VG-Tweak End

        var animatableClone = Spawn("ClientsideClone", initial);
        EnsureComp<EntityPickupAnimationComponent>(animatableClone);
        var val = metadata.EntityName;
        _metaData.SetEntityName(animatableClone, val);

        var sprite = Comp<SpriteComponent>(animatableClone);
        _sprite.CopySprite((uid, sprite0), (animatableClone, sprite));
        _sprite.SetVisible((animatableClone, sprite), true);

        // VG-Tweak Start
        // The copy travels across the holder, so it must draw above mobs while it exists.
        _sprite.SetDrawDepth((animatableClone, sprite), Math.Max(sprite.DrawDepth, (int) ContentDrawDepth.OverMobs));
        // VG-Tweak End

        var animations = Comp<AnimationPlayerComponent>(animatableClone);

        var despawn = EnsureComp<TimedDespawnComponent>(animatableClone);
        despawn.Lifetime = duration + 0.1f;
        _transform.SetLocalRotationNoLerp(animatableClone, initialAngle);

        var finalRotation = sprite.Rotation;
        var startRotation = finalRotation + Angle.FromDegrees(_random.NextFloat(-30f, 30f));
        _sprite.SetRotation((animatableClone, sprite), startRotation);

        _animations.Play(new Entity<AnimationPlayerComponent>(animatableClone, animations), new Animation
        {
            // VG-Tweak Start
            Length = TimeSpan.FromSeconds(duration),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(TransformComponent),
                    Property = nameof(TransformComponent.LocalPosition),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(initial.Position, 0),
                        new KeyFrame(final, duration, Easings.OutQuad)
                    }
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Rotation),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(startRotation, 0),
                        new KeyFrame(finalRotation, duration, Easings.OutQuad)
                    }
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Scale),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(sprite.Scale, 0),
                        new KeyFrame(sprite.Scale * 0.6f, duration, Easings.OutQuad)
                    }
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new KeyFrame(sprite.Color, 0),
                        new KeyFrame(sprite.Color.WithAlpha(0f), duration, Easings.InQuad)
                    }
                },
            }
            // VG-Tweak End
        }, "fancy_pickup_anim");

        return animatableClone;
    }
}
