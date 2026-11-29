namespace Content.Server._VanGuard.Arrivals.Components;

/// <summary>
/// Marks a player mob spawned by the late-arrivals system and ties it to its shuttle.
/// </summary>
[RegisterComponent]
public sealed partial class ArrivalsPassengerComponent : Component
{
    public EntityUid Shuttle;

    public TimeSpan BoardedAt;

    /// <summary>
    /// True once the welcome announcement for this passenger has been emitted.
    /// </summary>
    public bool Welcomed;

    /// <summary>
    /// True if this system added the FTL-smash immunity and should remove it on arrival.
    /// </summary>
    public bool GaveFtlImmunity;

    /// <summary>
    /// True if this system added arrival godmode and should remove it on arrival.
    /// </summary>
    public bool GaveGodmode;
}
