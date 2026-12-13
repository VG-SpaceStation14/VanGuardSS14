using System.Linq;
using System.Numerics;
using Content.Client._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Surgery;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Medicine.Surgery;

/// <summary>
///     Procedurally built surgery window: a list of body parts, each with the operations that can
///     currently be performed on it.
/// </summary>
public sealed class SurgeryWindow : DefaultWindow
{
    private readonly BoxContainer _content;
    private readonly SpriteDollView _doll;

    public event Action<string, string>? ProcedureSelected;

    public SurgeryWindow()
    {
        Title = Loc.GetString("vg-surgery-window-title");
        SetSize = new(380f, 460f);

        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VScrollEnabled = true,
            HorizontalExpand = true,
            VerticalExpand = true,
            MinSize = new Vector2(240f, 380f),
        };

        _content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        scroll.AddChild(_content);

        _doll = new SpriteDollView
        {
            MinSize = new Vector2(96f, 96f),
            SetSize = new Vector2(96f, 96f),
        };

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        body.AddChild(_doll);
        body.AddChild(scroll);
        AddChild(body);
    }

    public void UpdateState(SurgeryBuiState state)
    {
        _content.RemoveAllChildren();
        UpdateDoll(state);

        _content.AddChild(new Label
        {
            Text = state.Anesthetized
                ? Loc.GetString("vg-surgery-anesthetized")
                : Loc.GetString("vg-surgery-awake-warning"),
            FontColorOverride = state.Anesthetized ? Color.FromHex("#86efac") : Color.FromHex("#fca5a5"),
        });

        if (state.Parts.Count == 0)
        {
            _content.AddChild(new Label { Text = Loc.GetString("vg-surgery-no-procedures") });
            return;
        }

        var proto = IoCManager.Resolve<IPrototypeManager>();

        foreach (var part in state.Parts.OrderBy(p => p.Part))
        {
            var partName = Loc.GetString($"vg-anatomy-part-{part.Part.ToLowerInvariant()}");
            var text = part.Severed
                ? $"{partName} ({Loc.GetString("vg-surgery-part-severed")})"
                : $"{partName} — {(int) (part.Health * 100f)}%";

            if (part.Bleeding)
                text += $" [{Loc.GetString("vg-surgery-bleeding")}]";

            var healthColor = part.Health > 0.66f
                ? Color.FromHex("#86efac")
                : part.Health > 0.33f
                    ? Color.FromHex("#fde047")
                    : Color.FromHex("#fca5a5");

            var header = new Label
            {
                Text = text,
                FontColorOverride = part.Severed ? Color.FromHex("#c084fc") : healthColor,
            };

            var row = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 6,
            };

            if (part.DollState is { } dollState
                && AnatomyTextures.Get(AnatomyTextures.DollRsi, $"{dollState}{AnatomyTextures.Level(part.Health)}") is { } icon)
            {
                row.AddChild(new TextureRect
                {
                    Texture = icon,
                    MinSize = new Vector2(32f, 32f),
                    SetSize = new Vector2(32f, 32f),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                });
            }

            row.AddChild(header);
            _content.AddChild(row);

            foreach (var procedureId in part.Procedures)
            {
                if (!proto.TryIndex<SurgeryProcedurePrototype>(procedureId, out var procedure))
                    continue;

                var button = new Button
                {
                    Text = Loc.GetString(procedure.Name),
                };

                var stepNames = procedure.Steps
                    .Select(step => proto.TryIndex(step, out SurgeryStepPrototype? protoStep)
                        ? Loc.GetString(protoStep.Name)
                        : step.Id)
                    .ToList();

                if (stepNames.Count > 1)
                    button.ToolTip = string.Join(" → ", stepNames);

                var partId = part.Part;
                button.OnPressed += _ => ProcedureSelected?.Invoke(partId, procedureId);
                _content.AddChild(button);
            }

        }
    }

    private void UpdateDoll(SurgeryBuiState state)
    {
        var layered = new List<(int Layer, Robust.Client.Graphics.Texture Texture)>();
        var bleeding = new List<(int Layer, Robust.Client.Graphics.Texture Texture)>();

        foreach (var part in state.Parts)
        {
            if (!part.Present || string.IsNullOrEmpty(part.DollState))
                continue;

            var level = AnatomyTextures.Level(part.Health);

            if (AnatomyTextures.Get(AnatomyTextures.DollRsi, $"{part.DollState}{level}") is { } texture)
                layered.Add((part.DollLayer, texture));

            foreach (var extra in part.ExtraDollStates)
            {
                if (AnatomyTextures.Get(AnatomyTextures.DollRsi, $"{extra}{level}") is { } extraTexture)
                    layered.Add((part.DollLayer, extraTexture));
            }

            if (part.Bleeding
                && AnatomyTextures.Get(AnatomyTextures.DollRsi, $"{part.DollState}_b") is { } bleed)
            {
                bleeding.Add((part.DollLayer, bleed));
            }
        }

        layered.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        bleeding.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        _doll.Layers = layered.Select(p => p.Texture).Concat(bleeding.Select(p => p.Texture)).ToList();
    }
}
