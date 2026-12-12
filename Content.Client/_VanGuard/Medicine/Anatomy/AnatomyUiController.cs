using System.Linq;
using System.Numerics;
using Content.Client.Gameplay;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.Body;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Owns both anatomical widgets: the damage doll and the targeting widget.
/// </summary>
public sealed partial class AnatomyUiController : UIController, IOnStateChanged<GameplayState>
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityNetworkManager _net = default!;

    private AnatomyDollControl? _doll;
    private TargetingControl? _targeting;
    private float _accumulator;

    public void OnStateEntered(GameplayState state)
    {
        var screen = UIManager.ActiveScreen;
        if (screen == null)
            return;

        _targeting = new TargetingControl();
        _targeting.PartSelected += part => _net.SendSystemNetworkMessage(new SelectTargetPartEvent(part));
        screen.AddChild(_targeting);
        LayoutContainer.SetAnchorAndMarginPreset(_targeting, LayoutContainer.LayoutPreset.BottomRight,
            LayoutContainer.LayoutPresetMode.MinSize, margin: 16);

        _doll = new AnatomyDollControl();
        screen.AddChild(_doll);
        LayoutContainer.SetAnchorAndMarginPreset(_doll, LayoutContainer.LayoutPreset.BottomLeft,
            LayoutContainer.LayoutPresetMode.MinSize, margin: 16);
    }

    public void OnStateExited(GameplayState state)
    {
        _doll?.Dispose();
        _doll = null;
        _targeting?.Dispose();
        _targeting = null;
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _accumulator += args.DeltaSeconds;
        if (_accumulator < 0.2f)
            return;

        _accumulator = 0f;
        Refresh();
    }

    private void Refresh()
    {
        if (_doll == null || _targeting == null)
            return;

        var body = _player.LocalEntity;
        if (body is not { } mob || !EntityManager.TryGetComponent<BodyComponent>(mob, out var bodyComp)
            || bodyComp.Organs == null)
        {
            _doll.Visuals = new();
            _targeting.Zones = new();
            return;
        }

        var profile = EntityManager.TryGetComponent<MedicalAnatomyComponent>(mob, out var anatomy) && anatomy.Profile is { } profileId
            ? _proto.Index(profileId)
            : _proto.EnumeratePrototypes<AnatomyProfilePrototype>().FirstOrDefault();

        var parts = new Dictionary<string, (MedicalPartComponent Comp, AnatomyPartPrototype Proto)>();

        foreach (var organ in bodyComp.Organs.ContainedEntities)
        {
            if (!EntityManager.TryGetComponent<MedicalPartComponent>(organ, out var partComp) || partComp.Severed)
                continue;

            if (!_proto.TryIndex(partComp.Part, out var partProto))
                continue;

            parts[partProto.ID] = (partComp, partProto);
        }

        var visuals = new List<PartVisual>();
        foreach (var (comp, proto) in parts.Values.OrderBy(p => p.Proto.DollLayer))
        {
            var ratio = comp.MaxIntegrity <= 0f ? 0f : Math.Clamp(comp.Integrity / comp.MaxIntegrity, 0f, 1f);
            var color = HealthColor(ratio);
            visuals.Add(new PartVisual(
                new UIBox2(proto.DollOffset, proto.DollOffset + proto.DollSize),
                proto.ID,
                proto.DollColor,
                color,
                comp.BleedRate > 0f && !comp.BleedSuppressed));
        }

        _doll.Canvas = profile?.DollCanvas ?? new Vector2(64f, 96f);
        _doll.Visuals = visuals;

        var targeting = EntityManager.TryGetComponent<TargetingComponent>(mob, out var targetingComp) ? targetingComp : null;
        _targeting.Canvas = profile?.TargetCanvas ?? new Vector2(96f, 96f);
        _targeting.Selected = targeting?.Selected?.Id;

        var zones = new List<TargetZone>();
        foreach (var part in _proto.EnumeratePrototypes<AnatomyPartPrototype>())
        {
            var present = parts.TryGetValue(part.ID, out var state);
            var health = present && state.Comp.MaxIntegrity > 0f
                ? Math.Clamp(state.Comp.Integrity / state.Comp.MaxIntegrity, 0f, 1f)
                : 0f;

            zones.Add(new TargetZone(
                part.ID,
                new UIBox2(part.TargetOffset, part.TargetOffset + part.TargetSize),
                present,
                health,
                present && state.Comp.BleedRate > 0f && !state.Comp.BleedSuppressed));
        }

        _targeting.Zones = zones;
    }

    private static Color HealthColor(float ratio)
    {
        var red = new Color(0.75f, 0.15f, 0.15f);
        var yellow = new Color(0.85f, 0.7f, 0.15f);
        var green = new Color(0.25f, 0.65f, 0.3f);

        if (ratio <= 0.5f)
            return Color.InterpolateBetween(red, yellow, ratio * 2f);

        return Color.InterpolateBetween(yellow, green, (ratio - 0.5f) * 2f);
    }
}
