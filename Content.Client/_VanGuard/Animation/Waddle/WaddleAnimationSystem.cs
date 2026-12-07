using Content.Shared._VanGuard.Animation.Waddle;
using Content.Shared.Rotation;
using Content.Shared.Standing;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;

namespace Content.Client._VanGuard.Animation.Waddle;

/// <summary>
/// Plays the client-side step animation for <see cref="WaddleAnimationComponent"/>.
/// </summary>
public sealed partial class WaddleAnimationSystem : SharedWaddleAnimationSystem
{
    private const string Track = "vanguard-waddle";

    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WaddleAnimationComponent, AfterAutoHandleStateEvent>(OnStateHandled);
        SubscribeLocalEvent<WaddleAnimationComponent, AnimationCompletedEvent>(OnAnimationCompleted);
        SubscribeLocalEvent<WaddleAnimationComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStateHandled(Entity<WaddleAnimationComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateAnimation(ent);
    }

    private void OnAnimationCompleted(Entity<WaddleAnimationComponent> ent, ref AnimationCompletedEvent args)
    {
        if (args.Key != Track || !ent.Comp.IsWaddling)
            return;

        PlayAnimation(ent);
    }

    private void OnShutdown(Entity<WaddleAnimationComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.VisualActive)
            StopAnimation(ent);
    }

    protected override void UpdateAnimation(Entity<WaddleAnimationComponent> ent)
    {
        if (ent.Comp.IsWaddling)
            PlayAnimation(ent);
        else if (ent.Comp.VisualActive)
            StopAnimation(ent);
    }

    private void PlayAnimation(Entity<WaddleAnimationComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (!ent.Comp.VisualActive)
        {
            ent.Comp.BaseOffset = sprite.Offset;
            ent.Comp.BaseRotation = GetVerticalRotation(ent.Owner);
            ent.Comp.VisualActive = true;
        }

        if (_animation.HasRunningAnimation(ent.Owner, Track))
            return;

        _animation.Play(ent.Owner, BuildAnimation(ent.Comp), Track);
    }

    private void StopAnimation(Entity<WaddleAnimationComponent> ent)
    {
        _animation.Stop(ent.Owner, null, Track);
        ent.Comp.VisualActive = false;

        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.SetOffset((ent.Owner, sprite), ent.Comp.BaseOffset);

        if (!_standing.IsDown(ent.Owner))
            _sprite.SetRotation((ent.Owner, sprite), GetVerticalRotation(ent.Owner));
    }

    private Angle GetVerticalRotation(EntityUid uid)
    {
        return TryComp<RotationVisualsComponent>(uid, out var rotation)
            ? rotation.VerticalRotation
            : Angle.Zero;
    }

    private static Robust.Client.Animations.Animation BuildAnimation(WaddleAnimationComponent comp)
    {
        var length = MathF.Max(0.05f, (float) comp.StepDuration.TotalSeconds);
        var peak = length * 0.5f;
        var tilt = Angle.FromDegrees(comp.LastStep ? comp.Tilt : -comp.Tilt);
        comp.LastStep = !comp.LastStep;

        return new Robust.Client.Animations.Animation
        {
            Length = TimeSpan.FromSeconds(length),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(comp.BaseOffset, 0f),
                        new AnimationTrackProperty.KeyFrame(comp.BaseOffset + comp.Hop, peak),
                        new AnimationTrackProperty.KeyFrame(comp.BaseOffset, length),
                    },
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Rotation),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(comp.BaseRotation, 0f),
                        new AnimationTrackProperty.KeyFrame(comp.BaseRotation + tilt, peak),
                        new AnimationTrackProperty.KeyFrame(comp.BaseRotation, length),
                    },
                },
            },
        };
    }
}
