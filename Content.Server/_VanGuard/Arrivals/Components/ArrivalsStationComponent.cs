namespace Content.Server._VanGuard.Arrivals.Components;

/// <summary>
/// Per-station bookkeeping for the late-arrivals shuttle. Guarantees that only one shuttle accepting
/// passengers exists for a station; shuttles that are already departing are deliberately not referenced here.
/// </summary>
[RegisterComponent]
public sealed partial class ArrivalsStationComponent : Component
{
    /// <summary>
    /// The shuttle currently accepting passengers for this station, if any.
    /// </summary>
    public EntityUid? ActiveShuttle;
}
