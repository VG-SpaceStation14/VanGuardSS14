// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using Content.Client.Stylesheets.Palette;

namespace Content.Client.Stylesheets.Stylesheets;

public partial class NanotrasenStylesheet
{
    // VG-Tweak Start
    public override ColorPalette PrimaryPalette => VgPalette.ControlPalette;
    public override ColorPalette SecondaryPalette => VgPalette.SurfacePalette;
    // VG-Tweak End
    public override ColorPalette PositivePalette => Palettes.Green;
    public override ColorPalette NegativePalette => Palettes.Red;
    // VG-Tweak Start
    public override ColorPalette HighlightPalette => VgPalette.AccentPalette;
    // VG-Tweak End
}
