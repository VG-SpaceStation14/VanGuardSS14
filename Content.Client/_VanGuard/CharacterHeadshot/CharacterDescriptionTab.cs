using System;
using Robust.Client.UserInterface.Controls;
using FlavorTextControl = Content.Client.FlavorText.FlavorText;

namespace Content.Client._VanGuard.CharacterHeadshot;

/// <summary>
/// VanGuard description tab: the stock IC description editor plus the headshot field.
/// </summary>
public sealed class CharacterDescriptionTab : BoxContainer
{
    public FlavorTextControl TextControl { get; }
    public CharacterHeadshotEditor HeadshotEditor { get; }

    public event Action<string>? OnFlavorTextChanged;
    public event Action<string>? OnHeadshotUrlChanged;

    public CharacterDescriptionTab()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;
        SeparationOverride = 8;

        TextControl = new FlavorTextControl
        {
            VerticalExpand = true,
        };
        TextControl.OnFlavorTextChanged += content => OnFlavorTextChanged?.Invoke(content);

        HeadshotEditor = new CharacterHeadshotEditor();
        HeadshotEditor.OnHeadshotUrlChanged += url => OnHeadshotUrlChanged?.Invoke(url);

        AddChild(TextControl);
        AddChild(HeadshotEditor);
    }

    public void SetHeadshotUrl(string url)
    {
        HeadshotEditor.SetHeadshotUrl(url);
    }
}
