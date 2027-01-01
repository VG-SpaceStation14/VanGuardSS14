// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Robust.Shared.GameStates;

namespace Content.Shared._VanGuard.Vision;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CycloriteVisionComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Active = true;
}
