using Content.Client.UserInterface.Screens;
// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets.Sheetlets.Hud;

[CommonSheetlet]
public sealed class ChatGameScreenSheetlet : Sheetlet<PalettedStylesheet>
{
    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        return
        [
            // VG-Tweak Start
            E()
                .Class(SeparatedChatGameScreen.StyleClassChatContainer)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.Surface,
                    VgPalette.Border,
                    cutSize: 8f,
                    borderThickness: 1f)),
            E<OutputPanel>()
                .Class(SeparatedChatGameScreen.StyleClassChatOutput)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.SurfaceInset,
                    VgPalette.BorderSubtle,
                    cutSize: 4f,
                    borderThickness: 1f)),
            // VG-Tweak End
        ];
    }
}
