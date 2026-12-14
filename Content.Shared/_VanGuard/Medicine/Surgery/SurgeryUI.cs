using Content.Shared._VanGuard.Medicine.Anatomy;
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
    public readonly SurgeryStateFlags State;
    public readonly bool Fractured;
    public readonly Dictionary<string, int> NextSteps;

    public SurgeryPartEntry(string part, bool present, bool severed, float health, bool bleeding,
        string? dollState, int dollLayer, List<string> extraDollStates, List<string> procedures,
        SurgeryStateFlags state, bool fractured, Dictionary<string, int> nextSteps)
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
        State = state;
        Fractured = fractured;
        NextSteps = nextSteps;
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
    public readonly int StepIndex;

    public SurgeryPerformMessage(string part, string procedure, int stepIndex)
    {
        Part = part;
        Procedure = procedure;
        StepIndex = stepIndex;
    }
}

/// <summary>
///     Do-after event for a single surgical step. The chosen part, procedure and step index travel
///     with the event, so every step is validated and executed independently.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SurgeryDoAfterEvent : DoAfterEvent
{
    [DataField]
    public string Part = string.Empty;

    [DataField]
    public string Procedure = string.Empty;

    [DataField]
    public int StepIndex;

    public override DoAfterEvent Clone()
    {
        return new SurgeryDoAfterEvent
        {
            Part = Part,
            Procedure = Procedure,
            StepIndex = StepIndex,
        };
    }
}
