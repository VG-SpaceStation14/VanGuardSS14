using Content.Client._VanGuard.Styling;
using Content.Shared._VanGuard.NanoChat;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._VanGuard.NanoChat;

/// <summary>
///     A single NanoChat message bubble with a timestamp. Outgoing messages are
///     right-aligned and tinted with the NanoChat accent, incoming ones are
///     left-aligned on a dark panel.
/// </summary>
public sealed partial class NanoChatMessageBubble : BoxContainer
{
    public NanoChatMessageBubble(NanoChatMessage message, bool outgoing)
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(0, 1);

        var timeLabel = new Label
        {
            Text = message.Timestamp.ToString("hh\\:mm\\:ss"),
            HorizontalAlignment = outgoing ? HAlignment.Right : HAlignment.Left,
            Margin = new Thickness(outgoing ? 0 : 2, 0, outgoing ? 2 : 0, 0),
        };
        timeLabel.AddStyleClass("LabelSubText");
        AddChild(timeLabel);

        var content = message.Content;
        if (message.DeliveryFailed)
            content += $" ({Loc.GetString("nano-chat-delivery-failed")})";

        var panel = new PanelContainer
        {
            HorizontalAlignment = outgoing ? HAlignment.Right : HAlignment.Left,
            MaxWidth = 380f,
        };
        panel.AddStyleClass(outgoing ? VgStyleClass.PanelAccent : VgStyleClass.PanelInset);

        var text = new Label
        {
            Text = content,
            HorizontalExpand = true,
            Margin = new Thickness(6, 3, 6, 3),
        };
        panel.AddChild(text);
        AddChild(panel);
    }
}
