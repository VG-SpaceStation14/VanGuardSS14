using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Contamination;

/// <summary>
/// Tracks grime on an entity: the stuff that makes a body, a piece of clothing or an item dirty.
/// </summary>
/// <remarks>
/// Deliberately independent from <see cref="Content.Shared._VanGuard.Wetness.WetnessComponent"/> and
/// from bleeding. Contamination does not dry out on its own; it has to be washed off with water or
/// space cleaner.
///
/// The component keeps the colour of the dominant stain, the reagents that caused it and the DNA
/// that came with them. That makes a stained object useful for forensics: the scanner can report the
/// DNA of whoever bled on it, and washing the stain away destroys that evidence again.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class ContaminationComponent : Component
{
    /// <summary>
    /// Contamination level at which the entity is completely filthy.
    /// </summary>
    public const float MaxLevel = 1f;

    /// <summary>
    /// Current contamination, from 0 to <see cref="MaxLevel"/>.
    /// </summary>
    /// <remarks>
    /// Networked because item and clothing stains are drawn client-side from it.
    /// </remarks>
    [DataField, AutoNetworkedField]
    public float Level;

    /// <summary>
    /// Dominant colour of the stains on this entity.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color StainColor = Color.Gray;

    /// <summary>
    /// Contamination on the soles of the feet. Barefoot tracks come from this instead of the body
    /// stain, so handling bloody shoes cannot make clean bare feet leave bloody prints.
    /// </summary>
    [DataField]
    public float FeetLevel;

    /// <summary>
    /// Colour of the contamination on the soles.
    /// </summary>
    [DataField]
    public Color FeetColor = Color.White;

    /// <summary>
    /// Blood on the palms. Filled only when bare hands touch blood; gloves take the stain instead.
    /// Bloody hands leave splashes on walls and are washed away together with the body.
    /// </summary>
    [DataField]
    public float HandLevel;

    /// <summary>
    /// Colour of the blood on the hands.
    /// </summary>
    [DataField]
    public Color HandColor = Color.White;

    /// <summary>
    /// DNA of the blood on the hands, copied onto any evidence left with those hands.
    /// </summary>
    [DataField]
    public HashSet<string> HandDna = [];

    /// <summary>
    /// Reagents that make up the blood on the hands, used when examining.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> HandReagents = [];

    /// <summary>
    /// Contamination gained per unit of staining reagent that touches the entity.
    /// </summary>
    [DataField]
    public float ContaminationPerUnit = 0.015f;

    /// <summary>
    /// Contamination removed per unit of water or cleaner that touches the entity.
    /// </summary>
    [DataField]
    public float WashPerUnit = 0.05f;

    /// <summary>
    /// Upper bound for a single contact, so that a large spill does not cover the entity instantly.
    /// </summary>
    [DataField]
    public float MaxPickupPerContact = 0.18f;

    /// <summary>
    /// Current visual and gameplay stage of the contamination.
    /// </summary>
    public ContaminationPhase Phase => ContaminationRules.GetPhase(Level);

    /// <summary>
    /// How the current stain is distributed over the surface. Used by the shader to choose between
    /// droplets, streaks and soaked-in blotches.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ContaminationPattern Pattern = ContaminationPattern.Soak;

    /// <summary>
    /// Per-entity seed for the stain silhouette. Server-assigned so that every client draws the same
    /// blotches, while two items that receive the exact same contact still look different.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PatternSeed = -1;

    /// <summary>
    /// Surface material of this entity, resolved once from its prototypes and components.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ContaminationSurfaceKind Surface = ContaminationSurfaceKind.Unknown;

    /// <summary>
    /// Reagents that stained this entity, used by examine and forensics.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> Reagents = [];

    /// <summary>
    /// DNA that arrived with the stains. Cleared (and removed from the forensics evidence) when the
    /// stain is fully washed off.
    /// </summary>
    [DataField]
    public HashSet<string> Dna = [];

    /// <summary>
    /// Server-side throttle for stains caused by the entity's own bleeding.
    /// </summary>
    [DataField]
    public TimeSpan NextBleedStain;

    /// <summary>
    /// Damage taken since the last blood splash. A hit does not throw blood on its own; enough
    /// damage has to build up first, like the reference where only some hits splatter.
    /// </summary>
    [DataField]
    public float SplatterDamage;
}
