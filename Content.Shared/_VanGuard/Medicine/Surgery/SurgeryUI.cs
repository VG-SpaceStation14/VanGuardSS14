using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Medicine.Surgery;

[Serializable, NetSerializable]
public enum SurgeryUiKey : byte
{
    Key,
}

/// <summary>
///     One body part row in the surgery window.
/// </summary>
[Serializable, NetSerializable]
public sealed class SurgeryPartEntry
{
    public readonly string Part;
    public readonly bool Present;
    public readonly bool Severed;
    public readonly float Health;
    public readonly bool Bleeding;
    public readonly string? DollState;
    public readonly int DollLayer;
    public readonly List<string> ExtraDollStates;
    public readonly List<string> Procedures;

    public SurgeryPartEntry(string part, bool present, bool severed, float health, bool bleeding,
        string? dollState, int dollLayer, List<string> extraDollStates, List<string> procedures)
    {
        Part = part;
        Present = present;
        Severed = severed;
        Health = health;
        Bleeding = bleeding;
        DollState = dollState;
        DollLayer = dollLayer;
        ExtraDollStates = extraDollStates;
        Procedures = procedures;
    }
}

[Serializable, NetSerializable]
public sealed class SurgeryBuiState : BoundUserInterfaceState
{
    public readonly List<SurgeryPartEntry> Parts;
    public readonly bool Anesthetized;

    public SurgeryBuiState(List<SurgeryPartEntry> parts, bool anesthetized = false)
    {
        Parts = parts;
        Anesthetized = anesthetized;
    }
}

[Serializable, NetSerializable]
public sealed class SurgeryPerformMessage : BoundUserInterfaceMessage
{
    public readonly string Part;
    public readonly string Procedure;

    public SurgeryPerformMessage(string part, string procedure)
    {
        Part = part;
        Procedure = procedure;
    }
}

/// <summary>
///     Do-after event for a single surgical step. The procedure and part are read from the
///     patient's <see cref="SurgerySessionComponent"/> so that the event stays stateless.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SurgeryDoAfterEvent : DoAfterEvent
{
    public override DoAfterEvent Clone()
    {
        return new SurgeryDoAfterEvent();
    }
}
