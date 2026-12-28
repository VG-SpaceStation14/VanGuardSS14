using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.Medicine.Reagents;

/// <summary>
///     A single reagent entry reported by the health analyzer. Carries the prototype id
///     and the amount currently in the bloodstream; the localized name is resolved client
///     side so the server only ships the data and the localization stays a client concern.
/// </summary>
[Serializable, NetSerializable]
public sealed class ReagentStatus
{
    /// <summary>
    ///     Prototype id of the reagent, e.g. <c>Iron</c>. Used by the client to look up the
    ///     localized display name via <see cref="ReagentPrototype.LocalizedName"/>.
    /// </summary>
    public string Reagent = string.Empty;

    /// <summary>
    ///     Current amount of this reagent inside the bloodstream, in reagent units.
    /// </summary>
    public FixedPoint2 Quantity;

    public ReagentStatus() {}

    public ReagentStatus(string reagent, FixedPoint2 quantity)
    {
        Reagent = reagent;
        Quantity = quantity;
    }
}
