using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.DoAfter;
using Content.Shared.Inventory;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Medicine.Surgery;

[Serializable, NetSerializable]
public enum SurgeryUiKey : byte
{
    Key,
}

/// <summary>
///     Reason a surgical step or procedure cannot be performed now. The enum is sent to the
///     client so the window can explain why the next step is disabled; the server still re-checks
///     the real conditions before and after every do-after.
/// </summary>
[Serializable, NetSerializable]
public enum SurgeryFailure : byte
{
    None,
    Invalid,
    Unavailable,
    NeedLying,
    TooFar,
    CannotInteract,
    NeedTool,
    NeedLimb,
    WrongLimb,
    NeedOrgan,
    WrongStep,
    NotNeeded,
    ToolEmpty,
    /// <summary>
    ///     The body part cannot be reached because it is covered by clothing in the relevant
    ///     inventory slots. The player must strip the matching equipment before the step can run.
    /// </summary>
    NeedUncover,
}

public static class SurgeryFailureHelper
{
    public static LocId GetMessage(SurgeryFailure failure)
    {
        return failure switch
        {
            SurgeryFailure.NeedLying => "vg-surgery-need-lying",
            SurgeryFailure.TooFar => "vg-surgery-too-far",
            SurgeryFailure.CannotInteract => "vg-surgery-cannot-interact",
            SurgeryFailure.NeedTool => "vg-surgery-need-tool",
            SurgeryFailure.NeedLimb => "vg-surgery-need-part",
            SurgeryFailure.WrongLimb => "vg-surgery-wrong-part",
            SurgeryFailure.NeedOrgan => "vg-surgery-need-organ",
            SurgeryFailure.WrongStep => "vg-surgery-step-wrong-state",
            SurgeryFailure.NotNeeded => "vg-surgery-nothing-to-treat",
            SurgeryFailure.ToolEmpty => "vg-surgery-tool-empty",
            SurgeryFailure.NeedUncover => "vg-surgery-need-uncover",
            _ => "vg-surgery-invalid",
        };
    }
}

/// <summary>
///     A procedure offered for a part, with the next physical step and whether that step can be
///     started with the current tool/limb in hand.
/// </summary>
[Serializable, NetSerializable]
public sealed class SurgeryProcedureEntry
{
    public readonly string Procedure;
    public readonly int NextStep;
    public readonly bool StepAvailable;
    public readonly SurgeryFailure StepFailure;

    public SurgeryProcedureEntry(string procedure, int nextStep, bool stepAvailable, SurgeryFailure stepFailure)
    {
        Procedure = procedure;
        NextStep = nextStep;
        StepAvailable = stepAvailable;
        StepFailure = stepFailure;
    }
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
    public readonly List<SurgeryProcedureEntry> Procedures;
    public readonly SurgeryStateFlags State;
    public readonly bool Fractured;

    public SurgeryPartEntry(string part, bool present, bool severed, float health, bool bleeding,
        string? dollState, int dollLayer, List<string> extraDollStates, List<SurgeryProcedureEntry> procedures,
        SurgeryStateFlags state, bool fractured)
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
