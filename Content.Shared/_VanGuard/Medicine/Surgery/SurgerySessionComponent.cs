using Content.Shared._VanGuard.Medicine.Anatomy;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Surgery;

/// <summary>
///     Server-side state of an operation currently in progress on a patient.
/// </summary>
/// <remarks>
///     Progress is owned by this session, while the physical states of the body live in
///     <see cref="Anatomy.MedicalPartComponent.SurgeryState"/>. This keeps "who is doing what"
///     separate from "how the body currently looks".
/// </remarks>
[RegisterComponent]
public sealed partial class SurgerySessionComponent : Component
{
    [DataField]
    public EntityUid? Surgeon;

    [DataField]
    public ProtoId<AnatomyPartPrototype> Part;

    [DataField]
    public ProtoId<SurgeryProcedurePrototype> Procedure;

    [DataField]
    public int StepIndex;

    [DataField]
    public TimeSpan StartedAt;
}
