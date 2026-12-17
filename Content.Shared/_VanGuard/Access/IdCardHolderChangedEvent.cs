namespace Content.Shared._VanGuard.Access;

/// <summary>
///     Raised on an ID card holder after its card slot state changes. Client visuals use this even
///     when the appearance value did not change between two incoming states.
/// </summary>
public readonly record struct IdCardHolderChangedEvent;
