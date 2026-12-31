// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
namespace Content.Server._VanGuard.GameTicking.Rules.Components;

[RegisterComponent, Access(typeof(NightShiftRule))]
public sealed partial class NightShiftRuleComponent : Component
{
    /// <summary>
    /// The station whose night shift this event is forcing.
    /// </summary>
    [ViewVariables]
    public EntityUid? Station;
}
