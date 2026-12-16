// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets.Sheetlets;

[CommonSheetlet]
public sealed class ProgressBarSheetlet : Sheetlet<PalettedStylesheet>
{
    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        // VG-Tweak Start
        // Progress is part of the shared angular language and gets its colors from
        // the palette instead of hardcoded green/grey values.
        var progressBarBackground = VgStyleBoxes.CreatePanel(
            sheet.SecondaryPalette.BackgroundDark,
            VgPalette.Border,
            cutSize: 2f,
            borderThickness: 1f);
        progressBarBackground.SetContentMarginOverride(StyleBox.Margin.Vertical, 14.5f);

        var progressBarForeground = VgStyleBoxes.CreatePanel(
            sheet.HighlightPalette.Base,
            sheet.HighlightPalette.Base,
            cutSize: 2f,
            borderThickness: 0f);
        progressBarForeground.SetContentMarginOverride(StyleBox.Margin.Vertical, 14.5f);
        // VG-Tweak End

        return
        [
            E<ProgressBar>()
                .Prop(ProgressBar.StylePropertyBackground, progressBarBackground)
                .Prop(ProgressBar.StylePropertyForeground, progressBarForeground),
        ];
    }
}
