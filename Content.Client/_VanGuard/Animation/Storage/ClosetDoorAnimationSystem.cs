using System.Numerics;
using Content.Client.Lock.Visualizers;
using Content.Client.Storage.Visualizers;
using Content.Shared._VanGuard.Animation.Storage;
using Content.Shared.Lock;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VanGuard.Animation.Storage;

/// <summary>
/// Swinging door overlay for full-size closets, replacing their whole-sprite pulse.
/// </summary>
/// <remarks>
/// State changes are handled in <see cref="FrameUpdate"/> after <see cref="AppearanceSystem"/> so the storage
/// visualizer has already applied the new static door state before we hide it. That makes the hand-off from the
/// static door to the overlay happen inside a single frame, without a frame where both (or the wrong one) are seen.
/// The swing is advanced once per rendered frame from absolute game time, so it is smooth at any frame rate and
/// dropped frames do not accumulate error.
/// </remarks>
public sealed partial class ClosetDoorAnimationSystem : EntitySystem
{
    private const string OverlayPrototype = "ClientsideClone";
    private const string FallbackBackState = "generic_back";
    private const float PixelsPerMeter = 32f;

    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteTreeSystem _spriteTree = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, bool> _lastOpen = new();
    private readonly Dictionary<EntityUid, DoorAnimation> _animations = new();
    private readonly List<EntityUid> _finished = new();

    public override void Initialize()
    {
        base.Initialize();

        // EntityStorageVisualizerSystem reacts to AppearanceChangeEvent from inside AppearanceSystem.FrameUpdate.
        // Running after it lets us hide the static door after the visualizer has shown the new state, still before
        // the frame is rendered.
        UpdatesAfter.Add(typeof(AppearanceSystem));

        SubscribeLocalEvent<ClosetDoorAnimationComponent, ComponentShutdown>(OnShutdown);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var closets = EntityQueryEnumerator<ClosetDoorAnimationComponent, AppearanceComponent>();
        while (closets.MoveNext(out var uid, out var door, out var appearance))
        {
            if (!door.Enabled)
                continue;

            if (!_lastOpen.ContainsKey(uid) && TryComp<EntityStorageComponent>(uid, out var storage))
                _lastOpen[uid] = storage.Open;

            if (_appearance.TryGetData(uid, StorageVisuals.Open, out bool open, appearance))
                OnState(uid, open);
        }

        _finished.Clear();
        foreach (var (uid, animation) in _animations)
        {
            if (!Exists(uid) || !Exists(animation.Overlay))
            {
                _finished.Add(uid);
                continue;
            }

            if (!TryComp<ClosetDoorAnimationComponent>(uid, out var door) || !door.Enabled)
            {
                _finished.Add(uid);
                continue;
            }

            if (!TryComp<SpriteComponent>(uid, out var closetSprite))
            {
                _finished.Add(uid);
                continue;
            }

            // The visualizer may have re-enabled the static door this frame (or on a previous appearance change).
            // Keep it hidden for as long as the overlay is alive.
            HideStaticDoor(uid, closetSprite, animation);

            var t = ComputeProgress(animation.Duration, animation.StartTime, _timing.CurTime);
            var angle = MathHelper.Lerp(animation.FromAngle, animation.ToAngle, t);

            if (!Apply(animation, door, closetSprite, angle))
            {
                _finished.Add(uid);
                continue;
            }

            if (t >= 1f)
                _finished.Add(uid);
        }

        foreach (var uid in _finished)
            Finish(uid);
    }

    /// <summary>
    /// Normalized progress of an animation at <paramref name="now"/>.
    /// </summary>
    /// <remarks>
    /// This is a pure function of absolute time. It does not accumulate frame deltas, so a long frame moves the
    /// door to the pose it should have at that instant instead of restarting or lagging behind, and the result
    /// keeps monotonically growing with the time source.
    /// </remarks>
    public static float ComputeProgress(float duration, TimeSpan startTime, TimeSpan now)
    {
        if (duration <= 0f)
            return 1f;

        var elapsed = (float)(now - startTime).TotalSeconds;
        return Math.Clamp(elapsed / duration, 0f, 1f);
    }

    /// <summary>
    /// Door angle for an animation at <paramref name="now"/>, in degrees.
    /// </summary>
    public static float ComputeAngle(
        float fromAngle,
        float toAngle,
        float duration,
        TimeSpan startTime,
        TimeSpan now)
    {
        return MathHelper.Lerp(fromAngle, toAngle, ComputeProgress(duration, startTime, now));
    }

    private void OnState(EntityUid uid, bool open)
    {
        if (!_lastOpen.TryGetValue(uid, out var previous))
        {
            _lastOpen[uid] = open;
            return;
        }

        if (previous == open)
            return;

        _lastOpen[uid] = open;

        if (!TryComp<ClosetDoorAnimationComponent>(uid, out var door) || !door.Enabled || door.Duration <= 0f)
        {
            Finish(uid);
            return;
        }

        if (!TryComp<EntityStorageVisualsComponent>(uid, out var visuals)
            || !TryComp<SpriteComponent>(uid, out var closetSprite))
        {
            return;
        }

        // Match the source animation: opening always starts from the closed pose,
        // closing always starts from the fully open pose.
        var current = open ? 0f : door.OpenAngle;
        var target = open ? door.OpenAngle : 0f;

        StartAnimation(uid, visuals, closetSprite, door, current, target);
    }

    private void StartAnimation(
        EntityUid uid,
        EntityStorageVisualsComponent visuals,
        SpriteComponent closetSprite,
        ClosetDoorAnimationComponent door,
        float fromAngle,
        float toAngle)
    {
        if (_animations.TryGetValue(uid, out var animation) && Exists(animation.Overlay))
        {
            // Retarget the existing overlay. The start pose is intentional: the source animation reverses from
            // the closed/open end pose instead of continuing from an arbitrary mid-swing angle.
            animation.FromAngle = fromAngle;
            animation.ToAngle = toAngle;
            animation.TargetOpen = toAngle > 0f;
            animation.StartTime = _timing.CurTime;
            animation.Duration = door.Duration;
            animation.LastAngle = float.NaN;
            animation.LastState = null;

            // The storage visualizer may have just set the new target visibility for the static lock layer.
            // Capture it before hiding the static lock so Finish can put the layer back the way the visualizer
            // wants it.
            if (animation.LockSourceLayer != null)
                animation.LockTargetVisible = animation.LockSourceLayer.Visible;

            HideStaticDoor(uid, closetSprite, animation);
            Apply(animation, door, closetSprite, fromAngle);
            return;
        }

        Finish(uid);

        if (visuals.StateDoorClosed == null)
            return;

        if (!_sprite.TryGetLayer((uid, closetSprite), StorageVisualLayers.Door, out var doorLayer, false))
            return;

        var rsi = doorLayer.RSI ?? closetSprite.BaseRSI;
        if (rsi == null || !rsi.TryGetState(visuals.StateDoorClosed, out _))
            return;

        var backState = door.StateDoorBack;
        if (backState == null && visuals.StateBaseClosed != null)
            backState = $"{visuals.StateBaseClosed}_back";

        if (backState == null || !rsi.TryGetState(backState, out _))
            backState = FallbackBackState;

        if (!rsi.TryGetState(backState, out _))
            return;
        if (!rsi.TryGetState(visuals.StateDoorClosed, out _))
            return;

        // Lockers have an additional lock indicator layer on the front of the door. Mirror it on the overlay
        // so it swings with the door instead of staying at its resting position.
        SpriteComponent.Layer? lockLayer = null;
        RSI? lockRsi = null;
        if (_sprite.TryGetLayer((uid, closetSprite), LockVisualLayers.Lock, out var foundLock, false)
            && TryComp<LockComponent>(uid, out _))
        {
            lockRsi = foundLock.RSI ?? closetSprite.BaseRSI;
            if (lockRsi != null && lockRsi.TryGetState(foundLock.State, out _))
                lockLayer = foundLock;
        }

        var overlay = Spawn(OverlayPrototype, Transform(uid).Coordinates);
        EnsureComp<ClosetDoorOverlayComponent>(overlay);
        _transform.SetParent(overlay, uid);
        _transform.SetLocalPosition(overlay, Vector2.Zero);
        _transform.SetLocalRotation(overlay, Angle.Zero);

        var overlaySprite = Comp<SpriteComponent>(overlay);

        // The static door layer is drawn at (Sprite.Offset + Layer.Offset). For NoRotation sprites that
        // offset is applied in screen space, while Transform.LocalPosition would be applied in the parent's
        // rotated space. On rotated grids the two positions then diverge (the offset loses its Y component).
        // Put the same offset on the overlay's sprite so both layers use the same coordinate space.
        _sprite.SetOffset((overlay, overlaySprite), closetSprite.Offset + doorLayer.Offset);

        // Create the layer directly in the pose the first frame needs. There is no intermediate state to flash.
        var startState = fromAngle >= 90f ? backState : visuals.StateDoorClosed;
        _sprite.AddLayer((overlay, overlaySprite), new SpriteSpecifier.Rsi(rsi.Path, startState));
        _sprite.SetVisible((overlay, overlaySprite), true);
        _sprite.SetColor((overlay, overlaySprite), closetSprite.Color);
        overlaySprite.NoRotation = closetSprite.NoRotation;

        SpriteComponent.Layer? overlayLockLayer = null;
        if (lockLayer != null && lockRsi != null)
        {
            _sprite.AddLayer((overlay, overlaySprite), new SpriteSpecifier.Rsi(lockRsi.Path, lockLayer.State.Name!));
            if (_sprite.TryGetLayer((overlay, overlaySprite), 1, out var addedLock, false))
            {
                overlayLockLayer = addedLock;
                _sprite.LayerSetColor(addedLock, lockLayer.Color);

                // The lock indicator is unshaded in the closet sprite; keep that on the overlay too.
                if (lockLayer.ShaderPrototype is { } shaderPrototype)
                    overlaySprite.LayerSetShader(1, shaderPrototype.Id);
            }
        }

        animation = new DoorAnimation
        {
            Overlay = overlay,
            FromAngle = fromAngle,
            ToAngle = toAngle,
            StartTime = _timing.CurTime,
            Duration = door.Duration,
            TargetOpen = toAngle > 0f,
            FrontState = visuals.StateDoorClosed,
            BackState = backState,
            OriginalDoorColor = doorLayer.Color,
            HiddenDoorColor = doorLayer.Color.WithAlpha(0f),
            LastAngle = float.NaN,
            LastState = null,
            LockSourceLayer = lockLayer,
            LockOverlayLayer = overlayLockLayer,
            LockTargetVisible = lockLayer?.Visible ?? false,
            LockOffset = lockLayer != null ? lockLayer.Offset - doorLayer.Offset : Vector2.Zero,
        };
        _animations[uid] = animation;

        HideStaticDoor(uid, closetSprite, animation);
        Apply(animation, door, closetSprite, fromAngle);

        // The overlay was just queued for the sprite tree. Flush the queue now so it is drawn in the same frame
        // the static door is hidden; otherwise it would be missing for one frame.
        _spriteTree.UpdateTreePositions();
    }

    private bool Apply(DoorAnimation animation, ClosetDoorAnimationComponent door, SpriteComponent closetSprite, float angle)
    {
        if (!Exists(animation.Overlay)
            || !TryComp<SpriteComponent>(animation.Overlay, out var sprite))
        {
            return false;
        }

        if (!_sprite.TryGetLayer((animation.Overlay, sprite), 0, out var layer, false))
            return false;

        // Draw the animated door where the closet itself is drawn. It must participate in the normal
        // y-sorting with other objects (another closet in front is drawn above it) and stay below mobs,
        // exactly like the static door layer. Matching RenderOrder is important: the engine compares it
        // before y-sorting, so a larger value would put the door above every ordinary object again.
        _sprite.SetDrawDepth((animation.Overlay, sprite), closetSprite.DrawDepth);
        sprite.RenderOrder = closetSprite.RenderOrder;

        var state = angle >= 90f ? animation.BackState : animation.FrontState;
        var matrix = BuildMatrix(door, angle);

        if (!animation.LastAngle.Equals(angle) || animation.LastState != state)
        {
            animation.LastAngle = angle;
            animation.LastState = state;

            _sprite.LayerSetRsiState(layer, state);
            layer.LocalMatrix = matrix;
        }

        if (animation.LockOverlayLayer != null)
        {
            var lockSource = animation.LockSourceLayer;
            if (lockSource != null && animation.LockOverlayLayer.State != lockSource.State)
                _sprite.LayerSetRsiState(animation.LockOverlayLayer, lockSource.State);

            // The lock indicator is only on the front face of the door. It swings with the same hinge/shear
            // as the door while the front is visible and is hidden once the back of the door is shown.
            _sprite.LayerSetVisible(animation.LockOverlayLayer, angle < 90f);
            animation.LockOverlayLayer.LocalMatrix = Matrix3x2.CreateTranslation(animation.LockOffset) * matrix;
        }

        return true;
    }

    private static Matrix3x2 BuildMatrix(ClosetDoorAnimationComponent door, float angle)
    {
        var hinge = door.HingeX / PixelsPerMeter;
        var radians = angle * MathF.PI / 180f;
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);

        var shear = new Matrix3x2(cos, -sin * door.Squish, 0f, 1f, 0f, 0f);
        return Matrix3x2.CreateTranslation(-hinge, 0f)
               * shear
               * Matrix3x2.CreateTranslation(hinge, 0f);
    }

    private void HideStaticDoor(EntityUid uid, SpriteComponent sprite, DoorAnimation animation)
    {
        _sprite.LayerSetVisible((uid, sprite), StorageVisualLayers.Door, false);
        _sprite.LayerSetColor((uid, sprite), StorageVisualLayers.Door, animation.HiddenDoorColor);

        if (animation.LockSourceLayer != null)
            _sprite.LayerSetVisible((uid, sprite), LockVisualLayers.Lock, false);
    }

    private void Finish(EntityUid uid)
    {
        if (!_animations.Remove(uid, out var animation))
            return;

        if (Exists(animation.Overlay))
            Del(animation.Overlay);

        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var visible = true;
        if (TryComp<EntityStorageVisualsComponent>(uid, out var visuals))
        {
            var state = animation.TargetOpen ? visuals.StateDoorOpen : visuals.StateDoorClosed;
            visible = state != null;

            if (state != null
                && _sprite.TryGetLayer((uid, sprite), StorageVisualLayers.Door, out var doorLayer, false))
            {
                _sprite.LayerSetRsiState(doorLayer, state);
            }
        }

        _sprite.LayerSetVisible((uid, sprite), StorageVisualLayers.Door, visible);
        _sprite.LayerSetColor((uid, sprite), StorageVisualLayers.Door, animation.OriginalDoorColor);

        if (animation.LockSourceLayer != null)
            _sprite.LayerSetVisible((uid, sprite), LockVisualLayers.Lock, animation.LockTargetVisible);
    }

    private void OnShutdown(EntityUid uid, ClosetDoorAnimationComponent component, ComponentShutdown args)
    {
        Finish(uid);
        _lastOpen.Remove(uid);
    }

    private sealed class DoorAnimation
    {
        public EntityUid Overlay;
        public float FromAngle;
        public float ToAngle;
        public TimeSpan StartTime;
        public float Duration;
        public string FrontState = string.Empty;
        public string BackState = string.Empty;
        public bool TargetOpen;
        public Color OriginalDoorColor;
        public Color HiddenDoorColor;
        public float LastAngle = float.NaN;
        public string? LastState;
        public SpriteComponent.Layer? LockSourceLayer;
        public SpriteComponent.Layer? LockOverlayLayer;
        public bool LockTargetVisible;
        public Vector2 LockOffset;
    }
}
