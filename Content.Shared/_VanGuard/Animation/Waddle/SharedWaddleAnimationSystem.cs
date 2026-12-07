using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Gravity;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Timing;

namespace Content.Shared._VanGuard.Animation.Waddle;

/// <summary>
/// Keeps <see cref="WaddleAnimationComponent.IsWaddling"/> in sync with the entity's movement and state.
/// The animation itself is client-only, see the client side implementation.
/// </summary>
public abstract partial class SharedWaddleAnimationSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WaddleAnimationComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WaddleAnimationComponent, MoveInputEvent>(OnMoveInput);
        SubscribeLocalEvent<WaddleAnimationComponent, StoodEvent>(OnStood);

        SubscribeLocalEvent<WaddleAnimationComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<WaddleAnimationComponent, KnockedDownEvent>(OnKnockedDown);
        SubscribeLocalEvent<WaddleAnimationComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<WaddleAnimationComponent, BuckledEvent>(OnBuckled);
        SubscribeLocalEvent<WaddleAnimationComponent, MobStateChangedEvent>(OnMobStateChanged);

        SubscribeLocalEvent<GravityChangedEvent>(OnGravityChanged);
    }

    private void OnStartup(Entity<WaddleAnimationComponent> ent, ref ComponentStartup args)
    {
        if (HasDirectionalInput(ent.Owner))
            SetWaddling(ent, true);
        else
            UpdateAnimation(ent);
    }

    private void OnMoveInput(Entity<WaddleAnimationComponent> ent, ref MoveInputEvent args)
    {
        SetWaddling(ent, args.HasDirectionalMovement);
    }

    private void OnStood(Entity<WaddleAnimationComponent> ent, ref StoodEvent args)
    {
        if (HasDirectionalInput(ent.Owner))
            SetWaddling(ent, true);
    }

    private void OnDowned(Entity<WaddleAnimationComponent> ent, ref DownedEvent args)
    {
        SetWaddling(ent, false);
    }

    private void OnKnockedDown(Entity<WaddleAnimationComponent> ent, ref KnockedDownEvent args)
    {
        SetWaddling(ent, false);
    }

    private void OnStunned(Entity<WaddleAnimationComponent> ent, ref StunnedEvent args)
    {
        SetWaddling(ent, false);
    }

    private void OnBuckled(Entity<WaddleAnimationComponent> ent, ref BuckledEvent args)
    {
        SetWaddling(ent, false);
    }

    private void OnMobStateChanged(Entity<WaddleAnimationComponent> ent, ref MobStateChangedEvent args)
    {
        SetWaddling(ent, false);
    }

    private void OnGravityChanged(ref GravityChangedEvent args)
    {
        if (args.HasGravity)
            return;

        var query = EntityQueryEnumerator<WaddleAnimationComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (Transform(uid).GridUid != args.ChangedGridIndex)
                continue;

            SetWaddling((uid, comp), false);
        }
    }

    private bool HasDirectionalInput(EntityUid uid)
    {
        return TryComp<InputMoverComponent>(uid, out var mover)
               && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None;
    }

    /// <summary>
    /// Starts or stops the waddle unless the entity's current state forbids it.
    /// </summary>
    public void SetWaddling(Entity<WaddleAnimationComponent> ent, bool waddling)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        if (waddling && !CanWaddle(ent))
            waddling = false;

        if (ent.Comp.IsWaddling == waddling)
            return;

        ent.Comp.IsWaddling = waddling;
        DirtyField(ent, ent.Comp, nameof(WaddleAnimationComponent.IsWaddling));
        UpdateAnimation(ent);
    }

    /// <summary>
    /// Whether the entity is in a state where the waddle animation makes sense.
    /// </summary>
    public bool CanWaddle(EntityUid uid)
    {
        return _mobState.IsAlive(uid)
               && !_gravity.IsWeightless(uid)
               && _actionBlocker.CanMove(uid)
               && !_buckle.IsBuckled(uid)
               && !_standing.IsDown(uid)
               && Transform(uid).GridUid != null;
    }

    protected virtual void UpdateAnimation(Entity<WaddleAnimationComponent> ent)
    {
    }
}
