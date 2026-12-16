using System.Diagnostics.CodeAnalysis;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences.Loadouts.Effects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._VanGuard.Loadouts;

/// <summary>
///     Marks a loadout entry as selecting a wallet for the round-start identity finalizer.
///     The entry itself does not spawn an item; the finalizer creates the selected wallet once.
/// </summary>
public sealed partial class WalletLoadoutEffect : LoadoutEffect
{
    [DataField(required: true)]
    public EntProtoId Wallet;

    public override bool Validate(
        HumanoidCharacterProfile profile,
        RoleLoadout loadout,
        LoadoutPrototype proto,
        ICommonSession? session,
        IDependencyCollection collection,
        [NotNullWhen(false)] out FormattedMessage? reason)
    {
        reason = null;
        return true;
    }
}
