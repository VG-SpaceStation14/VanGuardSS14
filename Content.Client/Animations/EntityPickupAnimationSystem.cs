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
    ///     Used when the player picks up an entity and for movement transitions that
    ///     need a copy separate from the authoritative item.
    /// </summary>
    // VG-Tweak Start
    public EntityUid? AnimateEntityPickup(
        EntityUid uid,
        EntityCoordinates initial,
        Vector2 final,
        Angle initialAngle,
        bool sameTile = false,
        bool fadeOut = true,
        float duration = 0.3f,
        float arcHeight = 0f,
        Angle? finalAngle = null)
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
        // A same-tile pickup has no travel distance of its own. Lift the copy and jitter it sideways so
        // that picking an item up from under the player still reads as a movement. A same-tile drop
        // ends exactly at the item and gets its arc from the caller instead.
        if (sameTile)
        {
            var xOffset = _random.NextFloat(-6f, 6f) / EyeManager.PixelsPerMeter;
            initial = initial.Offset(new Vector2(xOffset, 0f));

            if (fadeOut)
                final += new Vector2(0f, 4f / EyeManager.PixelsPerMeter);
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
        var spin = fadeOut ? 30f : 20f;
        var startRotation = finalRotation + Angle.FromDegrees(_random.NextFloat(-spin, spin));
        _sprite.SetRotation((animatableClone, sprite), startRotation);

        var animation = new Animation
        {
            Length = TimeSpan.FromSeconds(duration),
        };

        // VG-Tweak Start
        var position = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(TransformComponent),
            Property = nameof(TransformComponent.LocalPosition),
            InterpolationMode = AnimationInterpolationMode.Linear,
        };

        if (arcHeight > 0f)
        {
            var midpoint = (initial.Position + final) / 2f + new Vector2(0f, arcHeight);
            position.KeyFrames.Add(new KeyFrame(initial.Position, 0f));
            // Keep the time parameter linear across the apex. OutQuad on the incoming keyframe and
            // InQuad on the outgoing one both have zero velocity at the apex, so the whole copy
            // stopped there for several frames before accelerating again.
            position.KeyFrames.Add(new KeyFrame(midpoint, duration * 0.5f));
            // KeyTime is the duration of the segment ending at the keyframe, not an absolute time.
            // Using the full duration here made the second half run at half speed and miss the end.
            position.KeyFrames.Add(new KeyFrame(final, duration * 0.5f));
        }
        else
        {
            position.KeyFrames.Add(new KeyFrame(initial.Position, 0f));
            position.KeyFrames.Add(new KeyFrame(final, duration, Easings.OutQuad));
        }

        animation.AnimationTracks.Add(position);

        if (finalAngle.HasValue && !finalAngle.Value.Equals(initialAngle))
        {
            animation.AnimationTracks.Add(new AnimationTrackComponentProperty
            {
                ComponentType = typeof(TransformComponent),
                Property = nameof(TransformComponent.LocalRotation),
                InterpolationMode = AnimationInterpolationMode.Linear,
                KeyFrames =
                {
                    new KeyFrame(initialAngle, 0f),
                    new KeyFrame(finalAngle.Value, duration, Easings.OutQuad),
                },
            });
        }

        animation.AnimationTracks.Add(new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = nameof(SpriteComponent.Rotation),
            InterpolationMode = AnimationInterpolationMode.Linear,
            KeyFrames =
            {
                new KeyFrame(startRotation, 0f),
                new KeyFrame(finalRotation, duration, Easings.OutQuad),
            },
        });
        animation.AnimationTracks.Add(new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = nameof(SpriteComponent.Scale),
            InterpolationMode = AnimationInterpolationMode.Linear,
            KeyFrames =
            {
                new KeyFrame(fadeOut ? sprite.Scale : sprite.Scale * 0.85f, 0f),
                new KeyFrame(fadeOut ? sprite.Scale * 0.6f : sprite.Scale, duration, Easings.OutQuad),
            },
        });

        if (fadeOut)
        {
            animation.AnimationTracks.Add(new AnimationTrackComponentProperty
            {
                ComponentType = typeof(SpriteComponent),
                Property = nameof(SpriteComponent.Color),
                InterpolationMode = AnimationInterpolationMode.Linear,
                KeyFrames =
                {
                    new KeyFrame(sprite.Color, 0f),
                    new KeyFrame(sprite.Color.WithAlpha(0f), duration, Easings.InQuad),
                },
            });
        }
        // VG-Tweak End

        _animations.Play(new Entity<AnimationPlayerComponent>(animatableClone, animations), animation, "fancy_pickup_anim");

        return animatableClone;
    }
}
