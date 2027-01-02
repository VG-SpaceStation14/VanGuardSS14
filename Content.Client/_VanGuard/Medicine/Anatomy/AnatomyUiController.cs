using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Content.Client.Gameplay;
using System.Numerics;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Owns both anatomical widgets: the sprite damage doll and the interactive targeting doll.
/// </summary>
public sealed partial class AnatomyUiController : UIController, IOnStateChanged<GameplayState>
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityNetworkManager _net = default!;

    private HealthDollGui? _doll;
    private TargetingControl? _targeting;
    private float _accumulator;
    private bool _ownsDoll;
    private bool _ownsTargeting;
    private bool _gameplayActive;

    public void OnStateEntered(GameplayState state)
    {
        _gameplayActive = true;
        UIManager.OnScreenChanged += OnScreenChanged;
        BindWidgets();
        _accumulator = 0f;
        Refresh();
    }

    public void OnStateExited(GameplayState state)
    {
        _gameplayActive = false;
        UIManager.OnScreenChanged -= OnScreenChanged;
        UnbindWidgets();
    }

    private void OnScreenChanged((UIScreen? Old, UIScreen? New) screens)
    {
        if (!_gameplayActive)
            return;

        BindWidgets();
        _accumulator = 0f;
        Refresh();
    }

    private void BindWidgets()
    {
        UnbindWidgets();

        var screen = UIManager.ActiveScreen;
        if (screen == null)
            return;

        _targeting = UIManager.GetActiveUIWidgetOrNull<TargetingControl>();
        _ownsTargeting = _targeting == null;
        if (_targeting == null)
        {
            _targeting = new TargetingControl();
            screen.AddChild(_targeting);
        }

        LayoutContainer.SetAnchorAndMarginPreset(_targeting, LayoutContainer.LayoutPreset.BottomRight,
            LayoutContainer.LayoutPresetMode.MinSize, margin: 5);
        _targeting.PartSelected += OnPartSelected;

        // The doll is declared in AlertsUI.xaml as a sibling of the alert list. It must never be
        // added to AlertContainer: AlertsUI casts every child of that container to AlertControl.
        _doll = UIManager.GetActiveUIWidgetOrNull<HealthDollGui>();
        _ownsDoll = _doll == null;
        if (_doll == null)
        {
            _doll = new HealthDollGui();
            screen.AddChild(_doll);
            LayoutContainer.SetAnchorAndMarginPreset(_doll, LayoutContainer.LayoutPreset.TopRight,
                LayoutContainer.LayoutPresetMode.MinSize, margin: 5);
        }

        _doll.ReportRequested += PrintLimbReport;
    }

    private void UnbindWidgets()
    {
        if (_targeting != null)
        {
            _targeting.PartSelected -= OnPartSelected;
            if (_ownsTargeting)
                _targeting.Dispose();
        }

        if (_doll != null)
        {
            _doll.ReportRequested -= PrintLimbReport;
            if (_ownsDoll)
                _doll.Dispose();
        }

        _targeting = null;
        _doll = null;
        _ownsTargeting = false;
        _ownsDoll = false;
    }

    private void PrintLimbReport()
    {
        var body = _player.LocalEntity;
        if (body is not { } mob || !EntityManager.TryGetComponent<BodyComponent>(mob, out var bodyComp)
            || bodyComp.Organs == null)
            return;

        var entries = new List<(ProtoId<AnatomyPartPrototype> Part, bool Present, float Integrity, float MaxIntegrity, bool Bleeding, bool Fractured)>();
        var seen = new HashSet<string>();

        foreach (var organ in bodyComp.Organs.ContainedEntities)
        {
            if (!EntityManager.TryGetComponent<MedicalPartComponent>(organ, out var part) || part.Severed)
                continue;

            entries.Add((part.Part, true, part.Integrity, part.MaxIntegrity,
                part.BleedRate > 0f && !part.BleedSuppressed, part.Fractured));
            seen.Add(part.Part.Id);
        }

        if (EntityManager.TryGetComponent<MedicalAnatomyComponent>(mob, out var anatomy))
        {
            foreach (var partId in anatomy.SeveredVisuals.Keys)
            {
                if (!seen.Add(partId.Id))
                    continue;

                var proto = _proto.Index(partId);
                entries.Add((partId, false, 0f, proto.MaxIntegrity, false, false));
            }
        }

        entries.Sort((a, b) =>
        {
            var order = _proto.Index<AnatomyPartPrototype>(a.Part).DisplayOrder
                .CompareTo(_proto.Index<AnatomyPartPrototype>(b.Part).DisplayOrder);
            return order != 0 ? order : string.CompareOrdinal(a.Part.Id, b.Part.Id);
        });

        var lines = new List<string> { Loc.GetString("vg-health-report-title") };

        foreach (var entry in entries)
        {
            var name = Loc.GetString($"vg-anatomy-part-{entry.Part.Id.ToLowerInvariant()}");
            var condition = AnatomyData.GetCondition(entry.Present, entry.Integrity, entry.MaxIntegrity);
            var line = entry.Present
                ? $"{name}: {(entry.MaxIntegrity <= 0f ? 0 : (int) MathF.Round(Math.Clamp(entry.Integrity / entry.MaxIntegrity, 0f, 1f) * 100f))}% {Loc.GetString(AnatomyData.GetConditionLoc(condition))}"
                : $"{name}: {Loc.GetString(AnatomyData.GetConditionLoc(condition))}";

            if (entry.Bleeding)
                line += $", {Loc.GetString("vg-anatomy-status-bleeding")}";
            if (entry.Fractured)
                line += $", {Loc.GetString("vg-anatomy-status-fractured")}";

            lines.Add(line);
        }

        // Local-only message: rendered by the chat UI on this client, never sent to the server.
        var text = string.Join("\n", lines);
        var message = new ChatMessage(ChatChannel.Local, text, text,
            EntityManager.GetNetEntity(mob), null, colorOverride: Color.White);
        UIManager.GetUIController<ChatUIController>().ProcessChatMessage(message, speechBubble: false);
    }

    private void OnPartSelected(string part)
    {
        _net.SendSystemNetworkMessage(new SelectTargetPartEvent(part));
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
        if (!_gameplayActive)
            return;

        EnsureWidgetsBoundToActiveScreen();

        if (_doll == null || _targeting == null)
            return;

        var body = _player.LocalEntity;
        BodyComponent? bodyComp = null;
        var show = body is { } local
                   && EntityManager.HasComponent<TargetingComponent>(local)
                   && EntityManager.TryGetComponent<BodyComponent>(local, out bodyComp)
                   && bodyComp.Organs != null;

        _targeting.Visible = show;
        _doll.Visible = show;

        if (!show || body is not { } mob || bodyComp is null || bodyComp.Organs == null)
        {
            ClearAnatomyWidgets();
            return;
        }

        var species = EntityManager.TryGetComponent<HumanoidProfileComponent>(mob, out var humanoid)
            ? humanoid.Species.Id
            : null;

        var parts = new Dictionary<string, (MedicalPartComponent Comp, AnatomyPartPrototype Proto)>();
        foreach (var organ in bodyComp.Organs.ContainedEntities)
        {
            if (!EntityManager.TryGetComponent<MedicalPartComponent>(organ, out var partComp) || partComp.Severed)
                continue;

            if (!_proto.TryIndex(partComp.Part, out var partProto))
                continue;

            parts[partProto.ID] = (partComp, partProto);
        }

        var layered = new List<(int Layer, Texture Texture)>();
        var bleeding = new List<(int Layer, Texture Texture)>();

        foreach (var (comp, proto) in parts.Values)
        {
            var prefix = ResolveDollState(proto, species);
            if (prefix == null)
                continue;

            var ratio = comp.MaxIntegrity <= 0f ? 0f : Math.Clamp(comp.Integrity / comp.MaxIntegrity, 0f, 1f);
            var level = AnatomyTextures.Level(ratio);

            foreach (var state in new[] { prefix }.Concat(proto.ExtraDollStates))
            {
                if (AnatomyTextures.Get(AnatomyTextures.DollRsi, $"{state}{level}") is { } texture)
                    layered.Add((proto.DollLayer, texture));

                if (comp.BleedRate > 0f && !comp.BleedSuppressed
                    && AnatomyTextures.Get(AnatomyTextures.DollRsi, $"{state}_b") is { } bleedTexture)
                {
                    bleeding.Add((proto.DollLayer, bleedTexture));
                }
            }
        }

        layered.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        bleeding.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        _doll.Layers = layered.Select(p => p.Texture).Concat(bleeding.Select(p => p.Texture)).ToList();


        var targeting = EntityManager.TryGetComponent<TargetingComponent>(mob, out var targetingComp)
            ? targetingComp
            : null;
        _targeting.Selected = targeting?.Selected?.Id;

        var zones = new List<TargetZone>();
        foreach (var part in _proto.EnumeratePrototypes<AnatomyPartPrototype>())
        {
            var state = part.TargetState ?? part.DollState;
            if (state == null)
                continue;

            var present = parts.TryGetValue(part.ID, out var partState);
            var selectable = present || part.SelectableWhenAbsent;
            var health = present && partState.Comp.MaxIntegrity > 0f
                ? Math.Clamp(partState.Comp.Integrity / partState.Comp.MaxIntegrity, 0f, 1f)
                : 0f;

            zones.Add(new TargetZone(
                part.ID,
                new UIBox2(part.TargetOffset, part.TargetOffset + part.TargetSize),
                selectable,
                health,
                present && partState.Comp.BleedRate > 0f && !partState.Comp.BleedSuppressed,
                AnatomyTextures.Get(AnatomyTextures.ZoneRsi, $"{state}_hover"),
                AnatomyTextures.Get(AnatomyTextures.ZoneRsi, $"{state}_selected"),
                AnatomyZoneMasks.Masks.TryGetValue(state, out var mask) ? mask : null));
        }

        // Smaller zones (hands, feet, head) win over larger ones when hit boxes overlap.
        zones.Sort((a, b) => (a.Box.Width * a.Box.Height).CompareTo(b.Box.Width * b.Box.Height));
        _targeting.Zones = zones;
    }

    /// <summary>
    ///     The active game screen is the owner of both HUD widgets. Besides the screen-change event,
    ///     validate that the cached references still point into that screen each refresh. This makes
    ///     the HUD recover even if another screen replacement path does not raise the event.
    /// </summary>
    private void EnsureWidgetsBoundToActiveScreen()
    {
        var screen = UIManager.ActiveScreen;
        if (screen == null)
        {
            if (_doll != null || _targeting != null)
                UnbindWidgets();

            return;
        }

        var activeTargeting = UIManager.GetActiveUIWidgetOrNull<TargetingControl>();
        var activeDoll = UIManager.GetActiveUIWidgetOrNull<HealthDollGui>();
        var targetBound = _targeting != null
                          && (_targeting == activeTargeting || _targeting.Parent == screen);
        var dollBound = _doll != null && (_doll == activeDoll || _doll.Parent == screen);

        if (!targetBound || !dollBound)
            BindWidgets();
    }

    private void ClearAnatomyWidgets()
    {
        _doll!.Layers = new();
        _targeting!.Layers = new();
        _targeting.Zones = new();
        _targeting.Selected = null;
    }

    private static string? ResolveDollState(AnatomyPartPrototype part, ProtoId<SpeciesPrototype>? species)
    {
        if (species is { } speciesId && part.SpeciesDollStates.TryGetValue(speciesId, out var speciesState))
            return speciesState;

        return part.DollState;
    }
}
