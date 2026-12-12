using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Medicine.Blood;

/// <summary>
///     A blood type: the reagents that make up the blood and the types it can be transfused into.
/// </summary>
/// <remarks>
///     Compatibility is data driven. A recipient accepts a donor when the donor type is listed in
///     <see cref="Accepts"/> or when the donor is a universal donor. Two different species bloods
///     therefore never mix, while ABO/Rh rules are expressed as plain data.
/// </remarks>
[Prototype("vgBloodType")]
public sealed partial class BloodTypePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    ///     Reagents that identify this blood. Used to pick a type for a species from its
    ///     bloodstream reference solution and to display the blood in diagnostics.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> Reagents = new();

    /// <summary>
    ///     Blood types this type accepts as donors.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<BloodTypePrototype>> Accepts = new();

    /// <summary>
    ///     Whether this blood can be given to anyone.
    /// </summary>
    [DataField]
    public bool UniversalDonor;

    /// <summary>
    ///     Toxin damage per unit of incompatible blood.
    /// </summary>
    [DataField]
    public float MismatchToxinPerUnit = 0.35f;
}
