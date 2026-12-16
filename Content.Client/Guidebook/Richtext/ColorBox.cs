using System.Diagnostics.CodeAnalysis;
// VG-Tweak Start
using Content.Client._VanGuard.Styling;
// VG-Tweak End
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Content.Client.Stylesheets.Palette; // Corvax-Guidebook

namespace Content.Client.Guidebook.Richtext;

[UsedImplicitly]
public sealed class ColorBox : PanelContainer, IDocumentTag
{
    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        HorizontalExpand = true;
        VerticalExpand = true;
        control = this;

        if (args.TryGetValue("Margin", out var margin))
            Margin = new Thickness(float.Parse(margin));

        if (args.TryGetValue("HorizontalAlignment", out var halign))
            HorizontalAlignment = Enum.Parse<HAlignment>(halign);
        else
            HorizontalAlignment = HAlignment.Stretch;

        if (args.TryGetValue("VerticalAlignment", out var valign))
            VerticalAlignment = Enum.Parse<VAlignment>(valign);
        else
            VerticalAlignment = VAlignment.Stretch;

        var styleBox =  new StyleBoxFlat();
        if (args.TryGetValue("Color", out var color))
            styleBox.BackgroundColor = Color.FromHex(color);

        if (args.TryGetValue("OutlineThickness", out var outlineThickness))
            styleBox.BorderThickness = new Thickness(float.Parse(outlineThickness));
        else
            styleBox.BorderThickness = new Thickness(1);

        if (args.TryGetValue("OutlineColor", out var outlineColor))
            styleBox.BorderColor = Color.FromHex(outlineColor);
        else
            // VG-Tweak Start
            styleBox.BorderColor = VgPalette.BorderStrong; // Corvax-Guidebook
            // VG-Tweak End

        PanelOverride = styleBox;

        return true;
    }
}
