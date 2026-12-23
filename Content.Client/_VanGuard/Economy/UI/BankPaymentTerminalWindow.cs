using System.Globalization;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Client._VanGuard.Styling;
using Content.Shared._VanGuard.Economy;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VanGuard.Economy.UI;

public sealed class BankPaymentTerminalWindow : FancyWindow
{
    public event Action<int>? OnLock;

    private readonly LineEdit _amountInput;
    private readonly Button _lockButton;
    private readonly Label _accountLabel;
    private readonly Label _hintLabel;
    private readonly Label _statusLabel;

    public BankPaymentTerminalWindow()
    {
        Title = Loc.GetString("bank-payment-terminal-window-title");
        MinSize = new Vector2(380, 260);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(12),
        };
        ContentsContainer.AddChild(root);

        root.AddChild(new Label
        {
            Text = Loc.GetString("bank-payment-terminal-header"),
            StyleClasses = { "LabelHeading" },
        });
        root.AddChild(new Label
        {
            Text = Loc.GetString("bank-payment-terminal-description"),
            StyleClasses = { "LabelSubText" },
        });

        root.AddChild(new Label
        {
            Text = Loc.GetString("bank-payment-terminal-amount"),
            StyleClasses = { "LabelSubText" },
        });
        _amountInput = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = Loc.GetString("bank-ui-amount-placeholder"),
        };
        root.AddChild(_amountInput);

        _lockButton = new Button
        {
            HorizontalExpand = true,
            Text = Loc.GetString("bank-payment-terminal-lock"),
        };
        _lockButton.AddStyleClass(VgStyleClass.PrimaryButton);
        _lockButton.OnPressed += _ =>
        {
            var amount = int.TryParse(_amountInput.Text.Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : 0;
            OnLock?.Invoke(amount);
        };
        root.AddChild(_lockButton);

        _accountLabel = new Label
        {
            ClipText = true,
            StyleClasses = { "LabelSubText" },
        };
        root.AddChild(_accountLabel);

        _hintLabel = new Label
        {
            Text = Loc.GetString("bank-payment-terminal-hint"),
            StyleClasses = { "LabelSubText" },
        };
        root.AddChild(_hintLabel);

        _statusLabel = new Label
        {
            StyleClasses = { "LabelSubText" },
            ClipText = true,
        };
        root.AddChild(_statusLabel);

        UpdateState(new BankPaymentTerminalUiState(false, 0, string.Empty));
    }

    public void UpdateState(BankPaymentTerminalUiState state)
    {
        _amountInput.Text = state.Amount > 0
            ? state.Amount.ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        _amountInput.Editable = !state.Locked;
        _lockButton.Text = state.Locked
            ? Loc.GetString("bank-payment-terminal-unlock")
            : Loc.GetString("bank-payment-terminal-lock");
        _accountLabel.Text = state.Locked
            ? Loc.GetString("bank-payment-terminal-account", ("owner", state.Owner))
            : Loc.GetString("bank-payment-terminal-not-locked");
        _statusLabel.Text = state.Locked
            ? Loc.GetString("bank-payment-terminal-status-locked")
            : string.Empty;
    }
}
