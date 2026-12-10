using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Washing;

/// <summary>
/// A washing machine: clothes go in, the drum runs for a while, and they come out clean.
/// </summary>
/// <remarks>
/// Washing itself is delegated to <see cref="SharedWashingSystem"/>, so the machine uses the same
/// contamination rules as a sink or a shower.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WashingMachineComponent : Component
{
    /// <summary>
    /// Container that holds the laundry.
    /// </summary>
    [DataField]
    public string ContainerId = "machine";

    /// <summary>
    /// How many items fit in one load.
    /// </summary>
    [DataField]
    public int Capacity = 5;

    /// <summary>
    /// How long a full cycle takes.
    /// </summary>
    [DataField]
    public TimeSpan CycleTime = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Contamination removed per second while the drum runs.
    /// </summary>
    [DataField]
    public float WashPerSecond = 0.1f;

    /// <summary>
    /// Contamination above which the load is shown as bloody.
    /// </summary>
    [DataField]
    public float BloodyThreshold = 0.1f;

    [DataField, AutoNetworkedField]
    public bool Open;

    [DataField, AutoNetworkedField]
    public bool Busy;

    [DataField, AutoNetworkedField]
    public bool HasItems;

    [DataField, AutoNetworkedField]
    public bool Bloody;

    [DataField]
    public SoundSpecifier DoorSound = new SoundPathSpecifier("/Audio/_VanGuard/Machines/washing_machine/click.ogg");

    [DataField]
    public SoundSpecifier WashSound = new SoundPathSpecifier("/Audio/_VanGuard/Machines/washing_machine/slosh.ogg");

    [ViewVariables]
    public TimeSpan NextUpdate;

    [ViewVariables]
    public TimeSpan CycleEnd;
}
