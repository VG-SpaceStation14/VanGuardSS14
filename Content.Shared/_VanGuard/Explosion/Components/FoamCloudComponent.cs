// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
namespace Content.Shared._VanGuard.Explosion.Components;

[RegisterComponent]
public sealed partial class FoamCloudComponent : Component
{
    /// <summary>
    /// Foam colour. Chemical foam takes the colour of its reagents instead.
    /// </summary>
    [DataField]
    public Color Color = Color.White;
}
