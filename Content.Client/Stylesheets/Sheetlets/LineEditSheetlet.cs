using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Stylesheets;
// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets.Sheetlets;

[CommonSheetlet]
public sealed class LineEditSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, ILineEditConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        // VG-Tweak Start
        // Inputs follow the same clipped-corner language as the rest of the UI.
        var lineEditStylebox = VgStyleBoxes.CreatePanel(
            VgPalette.SurfaceInset,
            VgPalette.Border,
            cutSize: 3f,
            borderThickness: 1f);
        lineEditStylebox.SetContentMarginOverride(StyleBox.Margin.Horizontal, 4);
        lineEditStylebox.SetContentMarginOverride(StyleBox.Margin.Vertical, 1);

        return
        [
            E<LineEdit>()
                .Prop(LineEdit.StylePropertyStyleBox, lineEditStylebox),
            E<LineEdit>()
                .Class(LineEdit.StyleClassLineEditNotEditable)
                .Prop("font-color", VgPalette.TextMuted),
            E<LineEdit>()
                .Pseudo(LineEdit.StylePseudoClassPlaceholder)
                .Prop("font-color", VgPalette.TextMuted),
            E<TextEdit>()
                .Pseudo(TextEdit.StylePseudoClassPlaceholder)
                .Prop("font-color", VgPalette.TextMuted),
        ];
        // VG-Tweak End
    }
}
