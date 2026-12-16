using Content.Client.Resources;
using Content.Client.Stylesheets.Fonts;
using Content.Client.Stylesheets.Palette;
using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Stylesheets;
using Content.Client.UserInterface.Controls;
// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets.Sheetlets;

[CommonSheetlet]
public sealed class WindowSheetlet<T> : Sheetlet<T>
    where T : PalettedStylesheet, IButtonConfig, IWindowConfig, IIconConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        IButtonConfig buttonCfg = sheet;
        IWindowConfig windowCfg = sheet;
        IIconConfig iconCfg = sheet;

        // VG-Tweak Start
        // Window chrome uses the shared angular surface instead of the legacy
        // blue-grey Nano slices, while keeping the clipped Vanguard silhouette.
        var headerStylebox = VgStyleBoxes.CreatePanel(
            VgPalette.Surface,
            VgPalette.Border,
            cutSize: 6f,
            borderThickness: 1f);

        var headerAlertStylebox = VgStyleBoxes.CreatePanel(
            sheet.NegativePalette.Background,
            sheet.NegativePalette.Base,
            cutSize: 6f,
            borderThickness: 1f);

        var windowFrameBox = VgStyleBoxes.WindowFrame();
        var borderedBackgroundBox = VgStyleBoxes.CreatePanel(
            VgPalette.Surface,
            VgPalette.Border,
            cutSize: 6f,
            borderThickness: 1f);
        // VG-Tweak End
        var closeButtonTex = sheet.GetTextureOr(iconCfg.CrossIconPath, NanotrasenStylesheet.TextureRoot);

        var leftPanel = StyleBoxHelpers.OpenLeftStyleBox(sheet);
        leftPanel.SetPadding(StyleBox.Margin.All, 0.0f);

        // TODO: maybe also change everything here to `NanoWindow` or something
        return
        [
            // TODO: KILL DEFAULT WINDOW (in a bit)
            E<Label>()
                .Class(DefaultWindow.StyleClassWindowTitle)
                .FontColor(sheet.HighlightPalette.Text)
                .Font(sheet.BaseFont.GetFont(14, FontKind.Bold)),
            E<Label>()
                .Class("windowTitleAlert")
                .FontColor(Color.White)
                .Font(sheet.BaseFont.GetFont(14, FontKind.Bold)),
            // TODO: maybe also change everything here to `NanoWindow` or something
            // VG-Tweak Start
            E()
                .Class(DefaultWindow.StyleClassWindowPanel)
                .Panel(windowFrameBox),
            // VG-Tweak End
            E()
                .Class(DefaultWindow.StyleClassWindowHeader)
                .Panel(headerStylebox),
            E()
                .Class(StyleClass.AlertWindowHeader)
                .Panel(headerAlertStylebox),
            E()
                .Class(StyleClass.BorderedWindowPanel)
                .Panel(borderedBackgroundBox),

            // Close button
            E<TextureButton>()
                .Class(DefaultWindow.StyleClassWindowCloseButton)
                .Prop(TextureButton.StylePropertyTexture, closeButtonTex)
                .Margin(3),
            // VG-Tweak Start
            E<TextureButton>()
                .Class(DefaultWindow.StyleClassWindowCloseButton)
                .PseudoNormal()
                .Modulate(sheet.SecondaryPalette.TextDark),
            E<TextureButton>()
                .Class(DefaultWindow.StyleClassWindowCloseButton)
                .PseudoHovered()
                .Modulate(sheet.NegativePalette.HoveredElement),
            E<TextureButton>()
                .Class(DefaultWindow.StyleClassWindowCloseButton)
                .PseudoPressed()
                .Modulate(sheet.NegativePalette.PressedElement),
            E<TextureButton>()
                .Class(DefaultWindow.StyleClassWindowCloseButton)
                .PseudoDisabled()
                .Modulate(sheet.NegativePalette.DisabledElement),
            // VG-Tweak End

            // Title
            E<Label>()
                .Class("FancyWindowTitle") // TODO: hardcoding class name
                .Font(ResCache.GetFont("/Fonts/Boxfont-round/Boxfont Round.ttf", 13)) // TODO: hardcoding font
                .FontColor(sheet.HighlightPalette.Text),

            // Help Button
            // VG-Tweak Start
            E<TextureButton>()
                .Class(FancyWindow.StyleClassWindowHelpButton)
                .Prop(TextureButton.StylePropertyTexture,
                    sheet.GetTextureOr(iconCfg.HelpIconPath, NanotrasenStylesheet.TextureRoot))
                .Prop(Control.StylePropertyModulateSelf, sheet.HighlightPalette.Element),
            E<TextureButton>()
                .Class(FancyWindow.StyleClassWindowHelpButton)
                .Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(Control.StylePropertyModulateSelf, sheet.HighlightPalette.HoveredElement),
            E<TextureButton>()
                .Class(FancyWindow.StyleClassWindowHelpButton)
                .Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(Control.StylePropertyModulateSelf, sheet.HighlightPalette.PressedElement),
            // VG-Tweak End

            // Footer
            // VG-Tweak Start
            E<Label>()
                .Class("WindowFooterText") // TODO: hardcoding font
                .Prop(Label.StylePropertyFont, sheet.BaseFont.GetFont(8))
                .Prop(Label.StylePropertyFontColor, sheet.SecondaryPalette.TextDark),
            // VG-Tweak End
        ];
    }
}
