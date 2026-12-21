#nullable enable
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Contamination;

/// <summary>
/// Tracks the chemical contamination sitting on an entity such as clothing, items or a humanoid.
/// </summary>
/// <remarks>
/// The contamination is stored as a real <see cref="Solution"/> on a <see cref="SolutionComponent"/>
/// with id <see cref="SolutionId"/>. Every addition, mix, wash or contact automatically goes
/// through <c>SharedSolutionContainerSystem</c>, so reactions, saturation, temperature and
/// overflow work exactly like they do for puddles and beakers.
///
/// <para>
/// The component-level visual fields (<see cref="Surface"/>, <see cref="Pattern"/>,
/// <see cref="PatternSeed"/>, <see cref="StainColor"/>, <see cref="HandColor"/>,
/// <see cref="FeetColor"/>, <see cref="HandReagents"/>, <see cref="HandDna"/>) drive the stain
/// shader and the examine text. They are mirrored from the underlying solution on the server so
/// the client can render without having to replicate the full chemistry state.
/// </para>
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class ContaminationComponent : Component
{
    /// <summary>
    /// The id used to look up the underlying <see cref="SolutionComponent"/>.
    /// </summary>
    public const string SolutionId = "contamination";

    /// <summary>
    /// Maximum value for any of the level-style fields. Picked so it covers the entire visual
    /// scale without overflowing the underlying solution, which is sized in real reagent units.
    /// </summary>
    public const float MaxLevel = 1f;

    /// <summary>
    /// Reagent volume in units that maps to a fully covered surface
    /// (<see cref="Level"/> = 1). The server keeps <see cref="Level"/> in lockstep with
    /// <c>solution.Volume / VolumeToLevel</c>.
    /// </summary>
    public const float VolumeToLevel = 50f;

    /// <summary>
    /// Surface material of the entity. Determines how readily the entity soaks up a stain, how
    /// easily it gives it off and how fast it washes.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ContaminationSurfaceKind Surface = ContaminationSurfaceKind.Unknown;

    /// <summary>
    /// How the most recent stain was applied. Drives the shader and the way the stain fades.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ContaminationPattern Pattern = ContaminationPattern.Soak;

    /// <summary>
    /// Stable random seed used by the visual stain shader. Set on first contact so a piece of
    /// clothing that has been wiped down several times does not show the same pattern every time.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PatternSeed = -1;

    /// <summary>
    /// Server-side dirtiness level, mapped to <see cref="Phase"/> via
    /// <see cref="ContaminationRules.GetPhase"/>.
    /// </summary>
    /// <remarks>
    /// Driven from the total volume of the underlying solution so the visual bucket and the
    /// chemical contents can never disagree.
    /// </remarks>
    [DataField, AutoNetworkedField]
    public float Level;

    /// <summary>
    /// Phase derived from <see cref="Level"/>. Used by the client to drive the stain shader and
    /// the examine text.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ContaminationPhase Phase = ContaminationPhase.Clean;

    /// <summary>
    /// How dirty the hands are. Only meaningful for mobs; zero for items.
    /// </summary>
    [DataField]
    public float HandLevel;

    /// <summary>
    /// How dirty the bare feet are. Only meaningful for mobs; zero for items.
    /// </summary>
    [DataField]
    public float FeetLevel;

    /// <summary>
    /// Maximum amount of contamination picked up in a single contact event. Prevents a deep
    /// puddle from soaking the entity instantly.
    /// </summary>
    [DataField]
    public float MaxPickupPerContact = 0.18f;

    /// <summary>
    /// Reagent units that translate into one unit of contamination level. Tweaked so a normal
    /// splash leaves a noticeable stain without covering a whole garment.
    /// </summary>
    [DataField]
    public float ContaminationPerUnit = 0.015f;

    /// <summary>
    /// Cooldown between bleed-driven stains. Prevents a bleed from dripping on the wearer's
    /// clothing every tick.
    /// </summary>
    [DataField]
    public TimeSpan NextBleedStain;

    /// <summary>
    /// Stain colour sampled from the most recently added staining reagent.
    /// </summary>
    /// <remarks>
    /// Purely cosmetic. The actual colour reactions of the chemistry system live in the
    /// underlying <see cref="Solution"/>.
    /// <para>
    /// Networked because the client renders the stain from it. Without the network field the
    /// client would keep the default colour and every stain would look the same.
    /// </para>
    /// </remarks>
    [DataField, AutoNetworkedField]
    public Color StainColor = Color.Gray;

    /// <summary>
    /// Colour sampled on the palms. Cosmetic.
    /// </summary>
    [DataField]
    public Color HandColor = Color.White;

    /// <summary>
    /// Colour sampled on the bare soles. Cosmetic.
    /// </summary>
    [DataField]
    public Color FeetColor = Color.White;

    /// <summary>
    /// Names of the reagent prototypes present in the underlying solution.
    /// </summary>
    /// <remarks>
    /// Mirrored from the solution so the client side can show a reagent list without having to
    /// replicate the entire solution. The server keeps this in sync with every
    /// <see cref="SolutionChangedEvent"/>.
    /// </remarks>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<ReagentPrototype>> Reagents = new();

    /// <summary>
    /// DNA traces collected by the staining reagents on the body or item.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> Dna = new();

    /// <summary>
    /// DNA traces collected by hand staining. Separate from <see cref="Dna"/> so washing the hands
    /// can clean up the forensic evidence they carry without touching the rest of the body.
    /// </summary>
    [DataField]
    public HashSet<string> HandDna = new();

    /// <summary>
    /// Tracks the underlying chemistry solution entity so that events fired on the solution can be
    /// routed back to the contamination component. Stored on the component itself because the
    /// contamination solution lives on a child entity managed by
    /// <see cref="SolutionManagerComponent"/> (the same pattern <c>towel</c> and
    /// <c>bloodstream</c> use), and the child needs to be tracked so that the visual level can be
    /// mirrored whenever its <see cref="SolutionChangedEvent"/> fires.
    /// </summary>
    [ViewVariables]
    public Entity<SolutionComponent>? Solution;

    /// <summary>
    /// Reagents the hands currently carry. Kept separate from <see cref="Reagents"/> for the same
    /// reason as <see cref="HandDna"/>.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> HandReagents = new();

    /// <summary>
    /// Damage accumulated on this entity that should bleed through to stains. When the threshold
    /// is reached, a portion of the damage is converted into a fresh stain.
    /// </summary>
    [DataField]
    public float SplatterDamage;

    /// <summary>
    /// Wash rate applied per unit of cleaning reagent touching the entity. The
    /// <see cref="WashContaminationEntityEffectSystem"/> uses this to translate the reagent quantity
    /// that triggered the effect into the contamination units the wash API expects.
    /// </summary>
    [DataField]
    public float WashPerUnit = 0.05f;
}

/// <summary>
/// Discrete contamination phases used by the client to choose the stain shader and the examine
/// text. Kept as a server-broadcast enum because the visual bucket must stay in sync with the
/// chemical bucket.
/// </summary>
[Serializable, NetSerializable]
public enum ContaminationPhase : byte
{
    Clean = 0,
    Spotted = 1,
    Patched = 2,
    Heavy = 3,
    Covered = 4,
}
