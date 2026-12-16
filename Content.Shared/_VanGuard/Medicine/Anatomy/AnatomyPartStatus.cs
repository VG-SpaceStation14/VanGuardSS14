using System.Collections.Generic;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Medicine.Anatomy;

/// <summary>
///     One row of the anatomical report sent to diagnostic interfaces. It is built on the server
///     from the real organ model, so the analyzer, the health doll report and the examine health
///     verb all describe the same body parts.
/// </summary>
[Serializable, NetSerializable]
public sealed class AnatomyPartStatus
{
    public string Part = string.Empty;
    public bool Present;
    public float Integrity;
    public float MaxIntegrity;
    public bool Bleeding;
    public bool Fractured;
    public string? DollState;
    public int DollLayer;
    public List<string> ExtraDollStates = new();
    public int Order;
}
