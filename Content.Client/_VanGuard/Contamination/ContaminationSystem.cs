using Content.Shared._VanGuard.Contamination;

namespace Content.Client._VanGuard.Contamination;

/// <summary>
/// Client half of the shared contamination system. Contamination has no client visuals of its own,
/// so this class only exists so that shared entity effects can resolve the shared type.
/// </summary>
public sealed partial class ContaminationSystem : SharedContaminationSystem;
