using Content.Shared.Light;
using Content.Shared.PDA;
using Robust.Client.GameObjects;
using Robust.Shared.Utility; // VG-Tweak

namespace Content.Client.PDA;

public sealed partial class PdaVisualizerSystem : VisualizerSystem<PdaVisualsComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, PdaVisualsComponent comp, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        if (args.TryGetData<string>(PdaVisuals.PdaType, out var pdaType))
            SpriteSystem.LayerSetRsiState((uid, args.Sprite), PdaVisualLayers.Base, pdaType);

        // VG-PDAScreens Start
        // The Screen layer is rendered with the unshaded shader so it glows when the PDA is on the floor.
        // It is hidden entirely when the PDA is unpowered (PdaVisuals.ScreenOn = false) instead of
        // showing an empty "screen-off" frame that would also be unshaded.
        if (AppearanceSystem.TryGetData<bool>(uid, PdaVisuals.ScreenOn, out var screenOn, args.Component))
            SpriteSystem.LayerSetVisible((uid, args.Sprite), PdaVisualLayers.Screen, screenOn);

        if (AppearanceSystem.TryGetData<SpriteSpecifier>(uid, PdaVisuals.ScreenState, out var screenState, args.Component))
            SpriteSystem.LayerSetSprite((uid, args.Sprite), PdaVisualLayers.Screen, screenState);
        // VG-PDAScreens End

        if (args.TryGetData<bool>(UnpoweredFlashlightVisuals.LightOn, out var isFlashlightOn))
            SpriteSystem.LayerSetVisible((uid, args.Sprite), PdaVisualLayers.Flashlight, isFlashlightOn);

        if (args.TryGetData<bool>(PdaVisuals.IdCardInserted, out var isCardInserted))
            SpriteSystem.LayerSetVisible((uid, args.Sprite), PdaVisualLayers.IdLight, isCardInserted);

        // VG-PDAScreens Start
        if (AppearanceSystem.TryGetData<bool>(uid, PdaVisuals.PenInserted, out var isPenInserted, args.Component))
            SpriteSystem.LayerSetVisible((uid, args.Sprite), PdaVisualLayers.Pen, isPenInserted);
        // VG-PDAScreens End
    }

    public enum PdaVisualLayers : byte
    {
        Base,
        Flashlight,
        IdLight,
        // VG-Tweak Start
        ScreenOff, // Static "off" frame shown when the PDA is unpowered. Always visible; sits underneath Screen.
        Screen,
        Pen
        // VG-Tweak End
    }
}
