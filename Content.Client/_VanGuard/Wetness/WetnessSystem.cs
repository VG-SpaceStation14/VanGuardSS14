using Content.Shared._VanGuard.Wetness;

namespace Content.Client._VanGuard.Wetness;

/// <summary>
/// Client half of the shared wetness system. Wetness visuals are produced by
/// <see cref="Content.Client._VanGuard.Droplets.DropletsSystem"/>; this class exists so that the
/// shared entity effects can resolve the server implementation through the shared type.
/// </summary>
public sealed partial class WetnessSystem : SharedWetnessSystem;
