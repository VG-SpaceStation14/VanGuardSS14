using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Stylesheets;
// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
// VG-Tweak Start
using Robust.Shared.Maths;
// VG-Tweak End
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets.Sheetlets;

[CommonSheetlet]
public sealed class TabContainerSheetlet<T> : Sheetlet<T> where T: PalettedStylesheet, ITabContainerConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        // VG-Tweak Start
        var tabContainerPanel = VgStyleBoxes.CreatePanel(
            sheet.SecondaryPalette.Background,
            VgPalette.Border,
            cutSize: 4f,
            borderThickness: 1f);

        var tabContainerBoxActive = new StyleBoxFlat
        {
            BackgroundColor = sheet.SecondaryPalette.BackgroundLight,
            BorderColor = sheet.HighlightPalette.Base,
            BorderThickness = new Thickness(0, 0, 0, 2),
        };
        tabContainerBoxActive.SetContentMarginOverride(StyleBox.Margin.Horizontal, 5);
        var tabContainerBoxInactive = new StyleBoxFlat(sheet.SecondaryPalette.Background);
        tabContainerBoxInactive.SetContentMarginOverride(StyleBox.Margin.Horizontal, 5);
        // VG-Tweak End

        return
        [
            E<TabContainer>()
                .Prop(TabContainer.StylePropertyPanelStyleBox, tabContainerPanel)
                .Prop(TabContainer.StylePropertyTabStyleBox, tabContainerBoxActive)
                .Prop(TabContainer.StylePropertyTabStyleBoxInactive, tabContainerBoxInactive),
        ];
    }
}
