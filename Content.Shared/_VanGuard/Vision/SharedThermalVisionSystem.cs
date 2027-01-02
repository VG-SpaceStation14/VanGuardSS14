// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Actions;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Vision;

public abstract partial class SharedThermalVisionSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actionsSystem = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    protected virtual bool IsPredict() => false;
    public EntProtoId Action = "ActionToggleThermal";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ThermalVisionComponent, MapInitEvent>(OnVisionInit);
        SubscribeLocalEvent<ThermalVisionComponent, ComponentShutdown>(OnVisionShutdown);
        SubscribeLocalEvent<ThermalVisionComponent, ToggleThermalVisionEvent>(OnToggleThermalVision);
    }

    private void OnVisionInit(Entity<ThermalVisionComponent> ent, ref MapInitEvent args)
    {
        _actionsSystem.AddAction(ent.Owner, ref ent.Comp.ActionEntity, Action);
    }

    private void OnVisionShutdown(Entity<ThermalVisionComponent> ent, ref ComponentShutdown args)
    {
        _actionsSystem.RemoveAction(ent.Comp.ActionEntity);
        ToggleOff(ent);
    }

    private void OnToggleThermalVision(Entity<ThermalVisionComponent> ent, ref ToggleThermalVisionEvent args)
    {
        if (args.Handled || IsPredict())
            return;

        args.Handled = true;
        ent.Comp.Active = !ent.Comp.Active;
        Dirty(ent);

        if (ent.Comp.Active)
            ToggleOn(ent);
        else
            ToggleOff(ent);

        var sound = ent.Comp.Active ? ent.Comp.SoundOn : ent.Comp.SoundOff;
        if (sound != null)
            _audio.PlayPredicted(sound, ent, args.Performer);
    }

    protected virtual void ToggleOn(Entity<ThermalVisionComponent> ent) { }
    protected virtual void ToggleOff(Entity<ThermalVisionComponent> ent) { }
}
