using Robust.Shared.Map;

namespace Content.Server._VanGuard.Arrivals.Components;

/// <summary>
/// Runtime state for one station's late-arrivals shuttle.
/// Only one shuttle per station may be in <see cref="ArrivalsShuttleState.InFlight"/> or
/// <see cref="ArrivalsShuttleState.Docked"/> at a time; a departing shuttle no longer accepts passengers.
/// Registered under a unique component prototype name to avoid colliding with the upstream
/// <c>ArrivalsShuttle</c> component.
/// </summary>
[RegisterComponent, ComponentProtoName("ArrivalsStationShuttle")]
public sealed partial class ArrivalsShuttleComponent : Component
{
    /// <summary>
    /// Station this shuttle belongs to and will dock with.
    /// </summary>
    public EntityUid Station;

    /// <summary>
    /// On-board intercom that performs TTS/text announcements.
    /// </summary>
    public EntityUid? Announcer;

    public ArrivalsShuttleState State = ArrivalsShuttleState.InFlight;

    /// <summary>
    /// Coordinates on the bluespace staging map where this shuttle was created and where it returns to.
    /// </summary>
    public EntityCoordinates? StagingCoordinates;

    /// <summary>
    /// When this shuttle was created.
    /// </summary>
    public TimeSpan SpawnTime;

    /// <summary>
    /// When this shuttle successfully docked with its station, or <see cref="TimeSpan.Zero"/> if it has not.
    /// </summary>
    public TimeSpan DockTime;

    /// <summary>
    /// When the empty-shuttle departure timer expires. <see cref="TimeSpan.Zero"/> means no timer is running.
    /// </summary>
    public TimeSpan DepartureTime;

    /// <summary>
    /// Earliest time for the next docking attempt after a failed one.
    /// </summary>
    public TimeSpan NextDockAttempt;

    /// <summary>
    /// Earliest time for the next departure attempt when the shuttle could not undock normally.
    /// </summary>
    public TimeSpan NextDepartureAttempt;

    public bool WelcomeAnnounced;
    public bool ArrivalAnnounced;
    public bool DepartureWarned;
    public bool DockBlockedWarned;

    /// <summary>
    /// Number of times the return FTL has been retried after a failure.
    /// </summary>
    public int ReturnAttempts;

    /// <summary>
    /// True while this shuttle may still receive passengers.
    /// </summary>
    [ViewVariables]
    public bool AcceptsPassengers => State is ArrivalsShuttleState.InFlight or ArrivalsShuttleState.Docked;
}

public enum ArrivalsShuttleState : byte
{
    /// <summary>
    /// Flying from the bluespace staging area to the station, or waiting for a free arrivals dock.
    /// </summary>
    InFlight,

    /// <summary>
    /// Docked at the station. Passengers can leave and join; the departure timer starts once the shuttle is empty.
    /// </summary>
    Docked,

    /// <summary>
    /// No longer accepting passengers. Returning to the bluespace staging area, then deleted.
    /// </summary>
    Departing,
}
