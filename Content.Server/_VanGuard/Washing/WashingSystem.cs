using Content.Shared._VanGuard.Washing;

namespace Content.Server._VanGuard.Washing;

/// <summary>
/// Server half of the shared washing helper. It owns no state; it exists so that server systems can
/// resolve <see cref="SharedWashingSystem"/>.
/// </summary>
public sealed partial class WashingSystem : SharedWashingSystem;
