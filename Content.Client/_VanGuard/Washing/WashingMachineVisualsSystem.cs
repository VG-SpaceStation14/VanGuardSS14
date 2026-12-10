using Content.Shared._VanGuard.Washing;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Washing;

/// <summary>
/// Picks the washing machine sprite state from the machine state: idle, loaded, bloody or spinning.
/// </summary>
public sealed partial class WashingMachineVisualsSystem : EntitySystem
{
    private const string MachineLayerKey = "machine";

    [Dependency] private SpriteSystem _sprite = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WashingMachineComponent, SpriteComponent>();

        while (query.MoveNext(out var uid, out var machine, out var sprite))
        {
            var target = (uid, sprite);

            if (!_sprite.LayerMapTryGet(target, MachineLayerKey, out var index, false))
                continue;

            var state = machine.Busy
                ? machine.Bloody ? "wm_running_1" : "wm_running_0"
                : machine.Open
                    ? machine.Bloody ? "wm_1_blood" : machine.HasItems ? "wm_1_1" : "wm_1_0"
                    : machine.Bloody ? "wm_0_blood" : machine.HasItems ? "wm_0_1" : "wm_0_0";

            // Do not restart the spin animation every frame.
            if (_sprite.LayerGetRsiState(target, index).Name == state)
                continue;

            _sprite.LayerSetRsiState(target, index, state);
        }
    }
}
