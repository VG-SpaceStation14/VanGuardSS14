// Copyright (c) Ephemeral Space contributors; 2024-2026 Starlight
// Source: Ephemeral Space (EphemeralSpace/ephemeral-space), ported via StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Trigger;

namespace Content.Shared._VanGuard.Camera.Trigger;

public sealed partial class ScreenshakeUserOnTriggerSystem : XOnTriggerSystem<ScreenshakeUserOnTriggerComponent>
{
    [Dependency] private ScreenshakeSystem _shake = default!;

    protected override void OnTrigger(Entity<ScreenshakeUserOnTriggerComponent> ent, EntityUid target,
        ref TriggerEvent args)
    {
        if (args.User is null) return;

        _shake.Screenshake(args.User.Value, ent.Comp.Translation, ent.Comp.Rotation);
        args.Handled = true;
    }
}
