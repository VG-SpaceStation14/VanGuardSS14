using System.Numerics;
using Content.Shared._VanGuard.Animation.Waddle;
using Content.Shared.Movement.Components;
using Content.Shared.Rotation;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Animation.Waddle;

/// <summary>
/// Drives the waddle pose from the distance the entity actually travels.
/// One step uses the same distance threshold as the entity's footstep sounds,
/// so the animation speeds up and slows down with movement instead of running on a timer.
/// </summary>
public sealed partial class WaddleAnimationSystem : SharedWaddleAnimationSystem
{
    /// <summary>
    /// A single frame moving further than this is a teleport, not a step.
    /// </summary>
    private const float MaxFrameDistance = 1f;

    private const float DefaultStepDistance = 1.5f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WaddleAnimationComponent, AfterAutoHandleStateEvent>(OnStateHandled);
        SubscribeLocalEvent<WaddleAnimationComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStateHandled(Entity<WaddleAnimationComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateAnimation(ent);
    }

    private void OnShutdown(Entity<WaddleAnimationComponent> ent, ref ComponentShutdown args)
    {
        ResetPose(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        var query = EntityQueryEnumerator<WaddleAnimationComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.IsWaddling)
            {
                if (comp.VisualActive)
                    ResetPose((uid, comp));

                continue;
            }

            var position = _transform.GetWorldPosition(xform);
            if (!comp.HasLastPosition)
            {
                comp.LastPosition = position;
                comp.HasLastPosition = true;
                continue;
            }

            var delta = position - comp.LastPosition;
            comp.LastPosition = position;
            var distance = delta.Length();

            if (distance > MaxFrameDistance)
            {
                comp.WalkedDistance = 0f;
                comp.HasLastPosition = false;
                ResetPose((uid, comp));
                continue;
            }

            var stepDistance = GetStepDistance(uid);
            if (stepDistance <= 0f)
                continue;

            comp.WalkedDistance += distance;
            while (comp.WalkedDistance >= stepDistance)
            {
                comp.WalkedDistance -= stepDistance;
                comp.StepSign = -comp.StepSign;
            }

            ApplyPose((uid, comp), comp.WalkedDistance / stepDistance);
        }
    }

    protected override void UpdateAnimation(Entity<WaddleAnimationComponent> ent)
    {
        if (!ent.Comp.IsWaddling)
            ResetPose(ent);
    }

    /// <summary>
    /// Mirrors the distance-based cadence used by <c>SharedMoverController</c> for footstep sounds.
    /// </summary>
    private float GetStepDistance(EntityUid uid)
    {
        if (!TryComp<MobMoverComponent>(uid, out var mobMover))
            return DefaultStepDistance;

        var running = !TryComp<InputMoverComponent>(uid, out var mover) || mover.Sprinting;
        return running
            ? mobMover.StepSoundMoveDistanceRunning
            : mobMover.StepSoundMoveDistanceWalking;
    }

    private void ApplyPose(Entity<WaddleAnimationComponent> ent, float phase)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (!ent.Comp.VisualActive)
        {
            ent.Comp.BaseOffset = sprite.Offset;
            ent.Comp.BaseRotation = GetVerticalRotation(ent.Owner);
            ent.Comp.VisualActive = true;
        }

        var wave = MathF.Sin(MathF.PI * phase);
        var offset = ent.Comp.BaseOffset + ent.Comp.Hop * wave;
        var rotation = ent.Comp.BaseRotation
                       + Angle.FromDegrees(ent.Comp.Tilt * ent.Comp.StepSign * wave);

        _sprite.SetOffset((ent.Owner, sprite), offset);
        _sprite.SetRotation((ent.Owner, sprite), rotation);
    }

    private void ResetPose(Entity<WaddleAnimationComponent> ent)
    {
        ent.Comp.WalkedDistance = 0f;
        ent.Comp.HasLastPosition = false;

        if (!ent.Comp.VisualActive)
            return;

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
}
