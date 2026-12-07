using DrawDepthValue = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._VanGuard.Character.SeeOver;

/// <summary>
/// An obstacle whose draw depth can be lowered for viewers that can see over its group.
/// </summary>
[RegisterComponent]
public sealed partial class SeeOverVisualsComponent : Component
{
    [DataField(required: true)]
    public string Group = string.Empty;

    [DataField]
    public int NormalDrawDepth = (int) DrawDepthValue.Overdoors;

    [DataField]
    public int LoweredDrawDepth = (int) DrawDepthValue.HighFloorObjects;
}
