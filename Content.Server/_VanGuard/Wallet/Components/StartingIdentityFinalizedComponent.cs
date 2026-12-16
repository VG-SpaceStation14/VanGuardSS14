using Robust.Shared.GameStates;

namespace Content.Server._VanGuard.Wallet.Components;

/// <summary>
///     Server-side marker preventing the round-start identity finalizer from processing the same mob twice.
/// </summary>
[RegisterComponent]
public sealed partial class StartingIdentityFinalizedComponent : Component
{
}
