using System.Numerics;
using Content.Client.Hands.Systems;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Direction = Robust.Shared.Maths.Direction;

namespace Content.Client.Hands
{
    public sealed partial class ShowHandItemOverlay : Overlay
    {
        [Dependency] private IConfigurationManager _cfg = default!;
        [Dependency] private IInputManager _inputManager = default!;
        [Dependency] private IClyde _clyde = default!;
        [Dependency] private IEntityManager _entMan = default!;

        private HandsSystem? _hands;
        private readonly IRenderTexture _renderBackbuffer;
        // VG-Tweak Start: the buffer must fit the held item at the largest supported UI scale (200%).
        internal const int RenderTargetSize = 128;
        // VG-Tweak End

        public override OverlaySpace Space => OverlaySpace.ScreenSpace;

        public Texture? IconOverride;
        public EntityUid? EntityOverride;

        public ShowHandItemOverlay()
        {
            IoCManager.InjectDependencies(this);

            // VG-Tweak Start: use a buffer that can fit the 200% UI scale.
            _renderBackbuffer = _clyde.CreateRenderTarget(
                (RenderTargetSize, RenderTargetSize),
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb, true),
                new TextureSampleParameters
                {
                    Filter = true
                }, nameof(ShowHandItemOverlay));
            // VG-Tweak End
        }

        protected override void DisposeBehavior()
        {
            base.DisposeBehavior();

            _renderBackbuffer.Dispose();
        }

        protected override bool BeforeDraw(in OverlayDrawArgs args)
        {
            if (!_cfg.GetCVar(CCVars.HudHeldItemShow))
                return false;

            return base.BeforeDraw(in args);
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            var mousePos = _inputManager.MouseScreenPosition;

            // Offscreen
            if (mousePos.Window == WindowId.Invalid)
                return;

            var screen = args.ScreenHandle;
            // VG-Tweak Start: the held-item icon, its offset, and action overrides follow the UI scale.
            var uiScale = (args.ViewportControl as Control)?.UIScale ?? 1f;
            var offset = _cfg.GetCVar(CCVars.HudHeldItemOffset);
            var offsetVec = GetHeldItemOffset(offset, uiScale);

            if (IconOverride != null)
            {
                var iconSize = IconOverride.Size * uiScale;
                screen.DrawTextureRect(IconOverride,
                    UIBox2.FromDimensions(mousePos.Position - iconSize / 2 + offsetVec, iconSize),
                    Color.White.WithAlpha(0.75f));
                return;
            }
            // VG-Tweak End

            _hands ??= _entMan.System<HandsSystem>();
            var handEntity = _hands.GetActiveHandEntity();

            if (handEntity == null || !_entMan.TryGetComponent(handEntity, out SpriteComponent? sprite))
                return;

            var halfSize = _renderBackbuffer.Size / 2;

            screen.RenderInRenderTarget(_renderBackbuffer, () =>
            {
                screen.DrawEntity(handEntity.Value, halfSize, new Vector2(1f, 1f) * uiScale, Angle.Zero, Angle.Zero, Direction.South, sprite);
            }, Color.Transparent);

            screen.DrawTexture(_renderBackbuffer.Texture, mousePos.Position - halfSize + offsetVec, Color.White.WithAlpha(0.75f));
        }

        // VG-Tweak Start: shared scaling formula for the held-item HUD.
        internal static Vector2 GetHeldItemOffset(float offset, float uiScale)
            => new Vector2(offset, offset) * uiScale;
        // VG-Tweak End
    }
}
