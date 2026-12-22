using Content.Client.Resources;
using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets.Sheetlets;

[CommonSheetlet]
public sealed class MonotoneCheckBoxSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, IButtonConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        IButtonConfig buttonCfg = sheet;

        // VG-Tweak Start: Vanguard monotone checkbox artwork.
        var monotoneCheckBoxTextureChecked = ResCache.GetTexture("/Textures/_VanGuard/Interface/Checkbox/monotone_checkbox_checked.png");
        var monotoneCheckBoxTextureUnchecked = ResCache.GetTexture("/Textures/_VanGuard/Interface/Checkbox/monotone_checkbox_unchecked.png");
        // VG-Tweak End

        return [
            E<TextureRect>()
                .Class(MonotoneCheckBox.StyleClassMonotoneCheckBox)
                .Prop(TextureRect.StylePropertyTexture, monotoneCheckBoxTextureUnchecked),
            E<TextureRect>()
                .Class(MonotoneCheckBox.StyleClassMonotoneCheckBox)
                .Class(CheckBox.StyleClassCheckBoxChecked)
                .Prop(TextureRect.StylePropertyTexture, monotoneCheckBoxTextureChecked),
        ];
    }
}
