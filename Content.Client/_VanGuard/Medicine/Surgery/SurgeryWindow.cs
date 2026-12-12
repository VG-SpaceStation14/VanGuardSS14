using System.Linq;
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

    public event Action<string, string>? ProcedureSelected;

    public SurgeryWindow()
    {
        Title = Loc.GetString("vg-surgery-window-title");
        SetSize = new(380f, 460f);

        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VScrollEnabled = true,
        };

        _content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
        };

        scroll.AddChild(_content);
        AddChild(scroll);
    }

    public void UpdateState(SurgeryBuiState state)
    {
        _content.RemoveAllChildren();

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

            _content.AddChild(header);

            foreach (var procedureId in part.Procedures)
            {
                if (!proto.TryIndex<SurgeryProcedurePrototype>(procedureId, out var procedure))
                    continue;

                var button = new Button
                {
                    Text = Loc.GetString(procedure.Name),
                };

                var partId = part.Part;
                button.OnPressed += _ => ProcedureSelected?.Invoke(partId, procedureId);
                _content.AddChild(button);
            }

        }
    }
}
