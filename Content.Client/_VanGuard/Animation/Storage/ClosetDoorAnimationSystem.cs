using System.Numerics;
using Content.Client.Storage.Visualizers;
using Content.Shared._VanGuard.Animation.Storage;
using Content.Shared.DrawDepth;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._VanGuard.Animation.Storage;

/// <summary>
/// Swinging door overlay for full-size closets, replacing their whole-sprite pulse.
/// </summary>
public sealed partial class ClosetDoorAnimationSystem : EntitySystem
{
    private const string OverlayPrototype = "ClientsideClone";
    private const string FallbackBackState = "generic_back";
    private const float PixelsPerMeter = 32f;

    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, bool> _lastOpen = new();
    private readonly Dictionary<EntityUid, DoorAnimation> _animations = new();
    private readonly List<EntityUid> _finished = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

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

            if (TryComp<SpriteComponent>(uid, out var closetSprite))
            {
                _sprite.LayerSetVisible((uid, closetSprite), StorageVisualLayers.Door, false);
                _sprite.LayerSetColor((uid, closetSprite), StorageVisualLayers.Door,
                    animation.OriginalDoorColor.WithAlpha(0f));
            }

            animation.Elapsed += frameTime;
            var t = Math.Clamp(animation.Elapsed / animation.Duration, 0f, 1f);
            var angle = MathHelper.Lerp(animation.FromAngle, animation.ToAngle, t);

            Apply(animation, door, angle);

            if (t >= 1f)
                _finished.Add(uid);
        }

        foreach (var uid in _finished)
            Finish(uid);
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
            animation.FromAngle = fromAngle;
            animation.ToAngle = toAngle;
            animation.TargetOpen = toAngle > 0f;
            animation.Elapsed = 0f;
            animation.Duration = door.Duration;
            Apply(animation, door, fromAngle);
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

        // Add the layer in the opposite state so the first Apply is a real state change,
        // not an early-returning assignment to the state it was created with.
        var initialLayerState = fromAngle >= 90f ? visuals.StateDoorClosed : backState;
        _sprite.AddLayer((overlay, overlaySprite), new SpriteSpecifier.Rsi(rsi.Path, initialLayerState));
        _sprite.SetVisible((overlay, overlaySprite), true);
        _sprite.SetColor((overlay, overlaySprite), closetSprite.Color);
        _sprite.SetDrawDepth((overlay, overlaySprite), (int) ContentDrawDepth.OverMobs);
        overlaySprite.RenderOrder = closetSprite.RenderOrder + 1;
        overlaySprite.NoRotation = closetSprite.NoRotation;

        _sprite.LayerSetVisible((uid, closetSprite), StorageVisualLayers.Door, false);

        animation = new DoorAnimation
        {
            Overlay = overlay,
            FromAngle = fromAngle,
            ToAngle = toAngle,
            TargetOpen = toAngle > 0f,
            Duration = door.Duration,
            FrontState = visuals.StateDoorClosed,
            BackState = backState,
            OriginalDoorColor = doorLayer.Color,
        };
        _animations[uid] = animation;

        Apply(animation, door, fromAngle);

        if (_sprite.TryGetLayer((overlay, overlaySprite), 0, out var initialLayer, false))
        {
            var initialState = fromAngle >= 90f ? animation.BackState : animation.FrontState;
            _sprite.LayerSetRsiState(initialLayer, initialState, refresh: true);
        }
    }

    private void Apply(DoorAnimation animation, ClosetDoorAnimationComponent door, float angle)
    {
        if (!Exists(animation.Overlay)
            || !TryComp<SpriteComponent>(animation.Overlay, out var sprite))
        {
            return;
        }

        var state = angle >= 90f ? animation.BackState : animation.FrontState;
        _sprite.SetDrawDepth((animation.Overlay, sprite), (int) ContentDrawDepth.OverMobs);

        if (!_sprite.TryGetLayer((animation.Overlay, sprite), 0, out var layer, false))
            return;

        _sprite.LayerSetRsiState(layer, state);

        var hinge = door.HingeX / PixelsPerMeter;
        var radians = angle * MathF.PI / 180f;
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);

        var shear = new Matrix3x2(cos, -sin * door.Squish, 0f, 1f, 0f, 0f);
        var matrix = Matrix3x2.CreateTranslation(-hinge, 0f)
                     * shear
                     * Matrix3x2.CreateTranslation(hinge, 0f);

        layer.LocalMatrix = matrix;
    }

    private void Finish(EntityUid uid)
    {
        if (_animations.Remove(uid, out var animation) && Exists(animation.Overlay))
            Del(animation.Overlay);

        if (TryComp<SpriteComponent>(uid, out var sprite))
        {
            var visible = true;
            if (animation != null && TryComp<EntityStorageVisualsComponent>(uid, out var visuals))
            {
                visible = animation.TargetOpen
                    ? visuals.StateDoorOpen != null
                    : visuals.StateDoorClosed != null;
            }

            _sprite.LayerSetVisible((uid, sprite), StorageVisualLayers.Door, visible);
            if (animation != null)
                _sprite.LayerSetColor((uid, sprite), StorageVisualLayers.Door, animation.OriginalDoorColor);
        }
    }

    private sealed class DoorAnimation
    {
        public EntityUid Overlay;
        public float FromAngle;
        public float ToAngle;
        public float Elapsed;
        public float Duration;
        public string FrontState = string.Empty;
        public string BackState = string.Empty;
        public bool TargetOpen;
        public Color OriginalDoorColor;
    }
}
