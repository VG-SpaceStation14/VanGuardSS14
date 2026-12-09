using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Wetness;

/// <summary>
/// Tracks how wet an entity currently is and how it dries out over time.
/// </summary>
/// <remarks>
/// This is the wetness of the body itself and is deliberately independent from
/// <see cref="Content.Shared._VanGuard.Contamination.ContaminationComponent"/> and from bleeding.
/// Water touching the entity, walking through water puddles and washing stations all feed this
/// component; it drains on its own after <see cref="DryingRate"/> reaches zero.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WetnessComponent : Component
{
    /// <summary>
    /// Wetness level at which the entity counts as completely soaked.
    /// </summary>
    public const float MaxLevel = 1f;

    /// <summary>
    /// Current wetness, from 0 to <see cref="MaxLevel"/>.
    /// </summary>
    /// <remarks>
    /// Server authoritative. Clients only receive <see cref="VisualLevel"/> so that drying does not
    /// generate a component state every tick.
    /// </remarks>
    [DataField]
    public float Level;

    /// <summary>
    /// How much wetness is lost per second while drying.
    /// </summary>
    /// <remarks>
    /// The default dries a completely soaked entity in 90 seconds.
    /// </remarks>
    [DataField]
    public float DryingRate = 1f / 90f;

    /// <summary>
    /// Wetness gained per unit of water reagent that touches the entity.
    /// </summary>
    /// <remarks>
    /// Used by <see cref="Content.Shared._VanGuard.EntityEffects.AddWetnessEntityEffectSystem"/>.
    /// </remarks>
    [DataField]
    public float WetnessPerUnit = 0.04f;

    /// <summary>
    /// Upper bound for wetness gained from a single contact, so a deep puddle does not soak the
    /// entity instantly.
    /// </summary>
    [DataField]
    public float MaxPickupPerContact = 0.35f;

    /// <summary>
    /// Minimal wetness needed for water to put the entity out if it is on fire.
    /// </summary>
    [DataField]
    public float ExtinguishThreshold = 0.25f;

    /// <summary>
    /// Time of the next drying update.
    /// </summary>
    [DataField]
    public TimeSpan NextDrying;

    /// <summary>
    /// Bucketed wetness used by the client-side droplet effect.
    /// </summary>
    [AutoNetworkedField]
    public WetnessLevel VisualLevel;

    /// <summary>
    /// Server-side cooldown so one puddle step cannot apply its effect twice through the step
    /// trigger and the collision end path.
    /// </summary>
    [DataField]
    public TimeSpan NextPuddleContact;

    /// <summary>
    /// Client-only runtime state: when the next visual droplet may be spawned.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextDroplet;
}

/// <summary>
/// Coarse wetness buckets. The client only needs these for visual pacing.
/// </summary>
[Serializable, NetSerializable]
public enum WetnessLevel : byte
{
    Dry = 0,
    Damp = 1,
    Wet = 2,
    Soaked = 3,
    Drenched = 4,
}

public static class WetnessLevelHelpers
{
    /// <summary>
    /// Maps a continuous wetness value onto its visual bucket.
    /// </summary>
    public static WetnessLevel FromLevel(float level)
    {
        return level switch
        {
            <= 0.02f => WetnessLevel.Dry,
            < 0.3f => WetnessLevel.Damp,
            < 0.55f => WetnessLevel.Wet,
            < 0.8f => WetnessLevel.Soaked,
            _ => WetnessLevel.Drenched,
        };
    }
}
