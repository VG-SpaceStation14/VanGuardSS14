using Content.Client.Stylesheets.SheetletConfigs;
// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets.Sheetlets;

[CommonSheetlet]
public sealed class PanelSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, IButtonConfig, IPanelConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        // VG-Tweak Start
        // Panels now use the same clipped-corner surface language as the windows.
        const float cut = 4f;
        const float border = 1f;
        const float contentMargin = 2f;

        var box = VgStyleBoxes.CreatePanel(
            sheet.SecondaryPalette.Background,
            VgPalette.Border,
            cut,
            border,
            contentMargin);
        var boxLight = VgStyleBoxes.CreatePanel(
            sheet.SecondaryPalette.BackgroundLight,
            VgPalette.Border,
            cut,
            border,
            contentMargin);
        var boxDark = VgStyleBoxes.CreatePanel(
            sheet.SecondaryPalette.BackgroundDark,
            VgPalette.Border,
            cut,
            border,
            contentMargin);
        var boxInsetDark = VgStyleBoxes.CreatePanel(
            sheet.SecondaryPalette.BackgroundDark,
            VgPalette.Border,
            cut,
            border,
            contentMargin);
        var boxDeep = VgStyleBoxes.CreatePanel(
            sheet.DeepPanelBackgroundColor,
            sheet.DeepPanelBorderColor,
            cut,
            border,
            contentMargin);
        var boxInsetDeep = VgStyleBoxes.CreatePanel(
            sheet.DeepPanelBackgroundColor,
            sheet.DeepPanelBorderColor,
            cut,
            border,
            contentMargin);

        var boxPositive = VgStyleBoxes.CreatePanel(
            sheet.PositivePalette.Background,
            sheet.PositivePalette.Base,
            cut,
            border,
            contentMargin);
        var boxNegative = VgStyleBoxes.CreatePanel(
            sheet.NegativePalette.Background,
            sheet.NegativePalette.Base,
            cut,
            border,
            contentMargin);
        var boxHighlight = VgStyleBoxes.CreatePanel(
            sheet.HighlightPalette.Background,
            sheet.HighlightPalette.Base,
            cut,
            border,
            contentMargin);
        var boxDropTarget = VgStyleBoxes.CreatePanel(
            sheet.ButtonPalette.BackgroundDark.WithAlpha(0.5f),
            sheet.ButtonPalette.Base,
            cut,
            border,
            contentMargin);

        return
        [
            E<PanelContainer>().Class(StyleClass.Panel).Panel(box),
            E<PanelContainer>().Class(StyleClass.PanelLight).Panel(boxLight),
            E<PanelContainer>().Class(StyleClass.PanelDark).Panel(boxDark),
            E<PanelContainer>().Class(StyleClass.PanelDeep).Panel(boxDeep),
            E<PanelContainer>().Class(StyleClass.PanelDropTarget).Panel(boxDropTarget),
            E<PanelContainer>().Class(StyleClass.PanelInsetDark).Panel(boxInsetDark),
            E<PanelContainer>().Class(StyleClass.PanelInsetDeep).Panel(boxInsetDeep),

            E<PanelContainer>().Class(StyleClass.Positive).Panel(boxPositive),
            E<PanelContainer>().Class(StyleClass.Negative).Panel(boxNegative),
            E<PanelContainer>().Class(StyleClass.Highlight).Panel(boxHighlight),

            E<PanelContainer>()
                .Class("BackgroundDark")
                .Prop(PanelContainer.StylePropertyPanel, boxDark),

            // panels that have the same corner bezels as buttons
            E()
                .Class(StyleClass.BackgroundPanel)
                .Prop(PanelContainer.StylePropertyPanel, StyleBoxHelpers.BaseStyleBox(sheet))
                .Modulate(sheet.SecondaryPalette.Background),
            E()
                .Class(StyleClass.BackgroundPanelDark)
                .Prop(PanelContainer.StylePropertyPanel, StyleBoxHelpers.BaseStyleBox(sheet))
                .Modulate(sheet.SecondaryPalette.BackgroundDark),
            E()
                .Class(StyleClass.BackgroundPanelOpenLeft)
                .Prop(PanelContainer.StylePropertyPanel, StyleBoxHelpers.OpenLeftStyleBox(sheet))
                .Modulate(sheet.SecondaryPalette.Background),
            E()
                .Class(StyleClass.BackgroundPanelOpenRight)
                .Prop(PanelContainer.StylePropertyPanel, StyleBoxHelpers.OpenRightStyleBox(sheet))
                .Modulate(sheet.SecondaryPalette.Background),
        ];
        // VG-Tweak End
    }
}
