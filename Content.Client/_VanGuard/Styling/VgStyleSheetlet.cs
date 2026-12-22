using System.Collections.Generic;
using System.Linq;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._VanGuard.Styling;

/// <summary>
///     Adds the shared Vanguard surface and button classes to the regular stylesheet
///     pipeline. Uses the existing sheetlet mechanism so there is no second style system.
/// </summary>
[CommonSheetlet]
public sealed class VgStyleSheetlet<T> : Sheetlet<T>
    where T : PalettedStylesheet
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        var rules = new List<StyleRule>
        {
            E<PanelContainer>()
                .Class(VgStyleClass.WindowFrame)
                .Panel(VgStyleBoxes.WindowFrame()),

            E<PanelContainer>()
                .Class("WindowHeadingBackground")
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.Surface,
                    VgPalette.Border,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.Background)
                .Panel(new StyleBoxFlat(VgPalette.Background)),

            E<PanelContainer>()
                .Class(VgStyleClass.Panel)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.Surface,
                    VgPalette.Border,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.PanelRaised)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.SurfaceRaised,
                    VgPalette.BorderStrong,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.PanelInset)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.SurfaceInset,
                    VgPalette.BorderSubtle,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.PanelAccent)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.Surface,
                    VgPalette.Accent,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.PanelHover)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.SurfaceRaised,
                    VgPalette.Accent,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.PanelPressed)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.SurfacePressed,
                    VgPalette.AccentPressed,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.PanelDisabled)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.SurfaceInset,
                    VgPalette.BorderSubtle,
                    cutSize: 6f,
                    borderThickness: 1f)),

            E<PanelContainer>()
                .Class(VgStyleClass.PanelTranslucent)
                .Panel(VgStyleBoxes.TranslucentPanel()),

            E<PanelContainer>()
                .Class(VgStyleClass.EditorPanel)
                .Panel(VgStyleBoxes.CreatePanel(
                    VgPalette.SurfaceRaised,
                    VgPalette.Border,
                    cutSize: 6f,
                    borderThickness: 1f,
                    contentMargin: 10f)),

            E<PanelContainer>()
                .Class(VgStyleClass.AccentLine)
                .Panel(VgStyleBoxes.AccentLine()),

            E<PanelContainer>()
                .Class(VgStyleClass.ColorSwatch)
                .Panel(new StyleBoxFlat(Color.White)),

            // Antagonist cards are ContainerButtons: the whole square is the
            // interactive element, including the name inside it.
            E<ContainerButton>()
                .Class(VgStyleClass.Panel)
                .Pseudo(ContainerButton.StylePseudoClassNormal)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.Surface, VgPalette.Border, 6f, 1f)),
            E<ContainerButton>()
                .Class(VgStyleClass.Panel)
                .Pseudo(ContainerButton.StylePseudoClassHover)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfaceRaised, VgPalette.Accent, 6f, 1f)),
            E<ContainerButton>()
                .Class(VgStyleClass.Panel)
                .Pseudo(ContainerButton.StylePseudoClassPressed)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfacePressed, VgPalette.AccentPressed, 6f, 1f)),
            E<ContainerButton>()
                .Class(VgStyleClass.Panel)
                .Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfaceInset, VgPalette.BorderSubtle, 6f, 1f)),

            E<ContainerButton>()
                .Class(VgStyleClass.PanelAccent)
                .Pseudo(ContainerButton.StylePseudoClassNormal)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.Surface, VgPalette.Accent, 6f, 1f)),
            E<ContainerButton>()
                .Class(VgStyleClass.PanelAccent)
                .Pseudo(ContainerButton.StylePseudoClassHover)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfaceRaised, VgPalette.AccentHover, 6f, 1f)),
            E<ContainerButton>()
                .Class(VgStyleClass.PanelAccent)
                .Pseudo(ContainerButton.StylePseudoClassPressed)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfacePressed, VgPalette.AccentPressed, 6f, 1f)),
            E<ContainerButton>()
                .Class(VgStyleClass.PanelAccent)
                .Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfaceInset, VgPalette.BorderSubtle, 6f, 1f)),

            E<ContainerButton>()
                .Class(VgStyleClass.PanelDisabled)
                .Pseudo(ContainerButton.StylePseudoClassNormal)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfaceInset, VgPalette.BorderSubtle, 6f, 1f)),
            E<ContainerButton>()
                .Class(VgStyleClass.PanelDisabled)
                .Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Box(VgStyleBoxes.CreatePanel(VgPalette.SurfaceInset, VgPalette.BorderSubtle, 6f, 1f)),

            E<TextureRect>()
                .Class(VgStyleClass.StatusBackground)
                .Modulate(VgPalette.SurfaceInset),

            E<Label>()
                .Class(VgStyleClass.Muted)
                .FontColor(VgPalette.TextMuted),
        };

        ButtonSheetlet<NanotrasenStylesheet>.MakeButtonRules(
            rules,
            VgPalette.AccentPalette,
            VgStyleClass.PrimaryButton);

        return rules.ToArray();
    }
}
