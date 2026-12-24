using System.Globalization;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Fragments;
using Content.Client._VanGuard.Styling;
using Content.Shared._VanGuard.Economy;
using Content.Shared.CartridgeLoader;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._VanGuard.Economy.UI;

public sealed partial class BankCartridgeUi : UIFragment
{
    private BoxContainer? _root;
    private BoxContainer? _content;
    private BoxContainer? _history;
    private Label? _balanceValue;
    private Label? _ownerValue;
    private Label? _accountValue;
    private Label? _historyCount;
    private Label? _loadingLabel;
    private PanelContainer? _noAccountPanel;
    private Label? _messageLabel;
    private PanelContainer? _authPanel;
    private Label? _authCardLabel;
    private LineEdit? _authPin;
    private Button? _authButton;
    private Label? _authStatus;
    private TabContainer? _tabs;
    private BankTransferControl? _transferControl;
    private BoundUserInterface? _ui;

    public override Control GetUIFragmentRoot()
    {
        return _root!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _ui = userInterface;
        // The cartridge BUI owns disposable controls now, so let it dispose the root.
        // UI tests construct the fragment without a BUI, so keep a plain fallback.
        _root = userInterface != null
            ? userInterface.CreateDisposableControl<BoxContainer>()
            : new BoxContainer();
        _root.Orientation = BoxContainer.LayoutOrientation.Vertical;
        _root.SeparationOverride = 8;
        _root.Margin = new Thickness(8);
        _root.HorizontalExpand = true;
        _root.VerticalExpand = true;

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 1,
        };
        header.AddChild(new Label
        {
            Text = Loc.GetString("bank-name"),
            StyleClasses = { "LabelHeading", "Highlight" },
        });
        header.AddChild(new Label
        {
            Text = Loc.GetString("bank-ui-personal-account"),
            StyleClasses = { "LabelSubText" },
        });
        _root.AddChild(header);

        _loadingLabel = new Label
        {
            Text = Loc.GetString("bank-ui-status-loading"),
            StyleClasses = { "LabelSubText" },
            HorizontalAlignment = Control.HAlignment.Center,
            Margin = new Thickness(0, 12),
        };

        _noAccountPanel = CreateMessagePanel("bank-ui-no-account");
        _messageLabel = (Label)_noAccountPanel.GetChild(0);
        _noAccountPanel.Visible = false;

        _content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            HorizontalExpand = true,
            VerticalExpand = true,
            Visible = false,
        };

        var balanceBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Margin = new Thickness(12, 10, 12, 10),
        };
        balanceBox.AddChild(new Label
        {
            Text = Loc.GetString("bank-ui-available-balance"),
            StyleClasses = { "LabelSubText" },
        });
        _balanceValue = new Label
        {
            StyleClasses = { "LabelHeadingBigger", "Positive" },
            ClipText = true,
        };
        balanceBox.AddChild(_balanceValue);
        _content.AddChild(new PanelContainer
        {
            StyleClasses = { VgStyleClass.PanelAccent },
            Children = { balanceBox },
        });

        var detailsBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Margin = new Thickness(12, 10, 12, 10),
        };
        detailsBox.AddChild(new Label
        {
            Text = Loc.GetString("bank-ui-account-holder"),
            StyleClasses = { "LabelSubText" },
        });
        _ownerValue = new Label
        {
            ClipText = true,
        };
        detailsBox.AddChild(_ownerValue);
        _accountValue = new Label
        {
            ClipText = true,
            StyleClasses = { "LabelSubText" },
        };
        detailsBox.AddChild(_accountValue);
        _content.AddChild(new PanelContainer
        {
            StyleClasses = { VgStyleClass.PanelInset },
            Children = { detailsBox },
        });

        _content.AddChild(new Separator { StyleClasses = { "LowDivider" } });

        var historyHeader = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };
        historyHeader.AddChild(new Label
        {
            Text = Loc.GetString("bank-ui-history"),
            StyleClasses = { "LabelHeading" },
            HorizontalExpand = true,
            ClipText = true,
        });
        _historyCount = new Label
        {
            StyleClasses = { "LabelSubText" },
            HorizontalAlignment = Control.HAlignment.Right,
            VerticalAlignment = Control.VAlignment.Center,
            ClipText = true,
        };
        historyHeader.AddChild(_historyCount);
        _content.AddChild(historyHeader);

        var history = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
        };
        _history = history;
        _content.AddChild(new PanelContainer
        {
            StyleClasses = { VgStyleClass.PanelInset },
            VerticalExpand = true,
            HorizontalExpand = true,
            Children =
            {
                new ScrollContainer
                {
                    VerticalExpand = true,
                    HorizontalExpand = true,
                    Margin = new Thickness(8),
                    Children = { history },
                },
            },
        });

        _transferControl = new BankTransferControl();
        _transferControl.OnSearchRequested += query =>
            _ui?.SendMessage(new CartridgeUiMessage(new BankCartridgeSearchMessage(query)));
        _transferControl.OnTransferRequested += (recipient, amount, requestId) =>
            _ui?.SendMessage(new CartridgeUiMessage(
                new BankCartridgeTransferMessage(recipient.AccountHolder, amount, requestId)));

        var overview = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        overview.AddChild(_content!);

        _root!.AddChild(_loadingLabel!);
        _root!.AddChild(_noAccountPanel!);

        _authPanel = new PanelContainer
        {
            Visible = false,
        };
        _authPanel.AddStyleClass(VgStyleClass.PanelInset);
        var authBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 5,
            Margin = new Thickness(12, 10, 12, 10),
        };
        _authCardLabel = new Label
        {
            StyleClasses = { "LabelSubText" },
            ClipText = true,
        };
        authBox.AddChild(_authCardLabel);
        authBox.AddChild(new Label
        {
            Text = Loc.GetString("bank-cartridge-pin-prompt"),
            StyleClasses = { "LabelSubText" },
        });
        _authPin = new LineEdit
        {
            HorizontalExpand = true,
            IsValid = text => text.Length <= 4,
            PlaceHolder = Loc.GetString("bank-cartridge-pin-placeholder"),
        };
        authBox.AddChild(_authPin);
        _authButton = new Button
        {
            Text = Loc.GetString("bank-cartridge-authorize"),
        };
        _authButton.AddStyleClass(VgStyleClass.PrimaryButton);
        _authButton.OnPressed += _ =>
            _ui?.SendMessage(new CartridgeUiMessage(new BankCartridgeAuthMessage(_authPin.Text.Trim())));
        authBox.AddChild(_authButton);
        _authStatus = new Label
        {
            StyleClasses = { "LabelSubText" },
            ClipText = true,
        };
        authBox.AddChild(_authStatus);
        _authPanel.AddChild(authBox);
        _root!.AddChild(_authPanel);

        _tabs = new TabContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Visible = false,
        };
        _tabs.AddChild(overview);
        _tabs.AddChild(_transferControl);
        _tabs.SetTabTitle(0, Loc.GetString("bank-tab-overview"));
        _tabs.SetTabTitle(1, Loc.GetString("bank-tab-transfers"));
        _root!.AddChild(_tabs);
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not BankCartridgeUiState cartridgeState ||
            _content == null ||
            _balanceValue == null ||
            _ownerValue == null ||
            _accountValue == null ||
            _historyCount == null ||
            _history == null ||
            _loadingLabel == null ||
            _noAccountPanel == null ||
            _transferControl == null)
        {
            return;
        }

        var bankState = cartridgeState.Account;
        _transferControl.UpdateState(cartridgeState.Transfer, bankState);
        _loadingLabel.Visible = false;

        var hasAccount = !string.IsNullOrWhiteSpace(bankState.AccountId);
        var authorized = bankState.Authorized;
        var hasCard = bankState.HasCard;

        _content.Visible = hasAccount && authorized;
        _tabs!.Visible = authorized;
        _history.RemoveAllChildren();

        if (!authorized)
        {
            _noAccountPanel.Visible = !hasCard || bankState.LastStatus == BankTransactionStatus.NoAccount;
            if (_messageLabel != null)
            {
                _messageLabel.Text = !hasCard
                    ? Loc.GetString("bank-cartridge-no-card")
                    : Loc.GetString("bank-cartridge-card-unlinked");
            }

            _authPanel!.Visible = hasCard && bankState.LastStatus != BankTransactionStatus.NoAccount;
            _authCardLabel!.Text = hasCard
                ? Loc.GetString("bank-cartridge-card", ("owner", bankState.CardOwnerName))
                : string.Empty;
            _authStatus!.Text = bankState.LastStatus switch
            {
                BankTransactionStatus.WrongPin => Loc.GetString("bank-atm-status-wrong-pin"),
                BankTransactionStatus.NotAuthorized => Loc.GetString("bank-atm-status-not-authorized"),
                _ => string.Empty,
            };
            _authStatus.Visible = _authStatus.Text.Length > 0;
            return;
        }

        _noAccountPanel.Visible = false;
        _authPanel!.Visible = false;
        _authPin!.SetText(string.Empty, invokeEvent: false);
        if (!hasAccount)
            return;

        _balanceValue.Text = Loc.GetString("bank-ui-balance-amount",
            ("balance", bankState.Balance.ToString("N0", CultureInfo.CurrentCulture)));
        _ownerValue.Text = string.IsNullOrWhiteSpace(bankState.OwnerName)
            ? "—"
            : bankState.OwnerName;
        _accountValue.Text = Loc.GetString("bank-ui-masked-account",
            ("account", Mask(bankState.AccountId!)));
        _historyCount.Text = Loc.GetString("bank-ui-history-count",
            ("count", bankState.Transactions.Count.ToString(CultureInfo.CurrentCulture)));
        _historyCount.Visible = bankState.Transactions.Count > 0;

        if (bankState.Transactions.Count == 0)
        {
            _history.AddChild(new Label
            {
                Text = Loc.GetString("bank-ui-history-empty"),
                StyleClasses = { "LabelSubText" },
                HorizontalAlignment = Control.HAlignment.Center,
                Margin = new Thickness(0, 12),
            });
            return;
        }

        foreach (var transaction in bankState.Transactions)
        {
            _history.AddChild(CreateHistoryRow(transaction));
        }
    }

    private static PanelContainer CreateHistoryRow(BankUiTransaction transaction)
    {
        var row = new PanelContainer
        {
            StyleClasses = { VgStyleClass.PanelInset },
            Margin = new Thickness(0, 0, 0, 2),
        };

        var rowBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            HorizontalExpand = true,
            Margin = new Thickness(10, 6, 8, 6),
        };

        var details = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 1,
            HorizontalExpand = true,
        };
        details.AddChild(new Label
        {
            Text = Reason(transaction.Reason),
            ClipText = true,
        });

        var delta = transaction.Delta >= 0
            ? $"+{transaction.Delta:N0}"
            : $"{transaction.Delta:N0}";
        details.AddChild(new Label
        {
            Text = delta,
            FontColorOverride = transaction.Delta >= 0 ? VgPalette.SuccessText : VgPalette.DangerText,
            ClipText = true,
            Align = Label.AlignMode.Right,
        });
        details.AddChild(new Label
        {
            Text = FormatTime(transaction.Time),
            StyleClasses = { "LabelSubText" },
        });

        if (transaction.Reason is "bank-transfer-out" or "bank-transfer-in"
            && !string.IsNullOrWhiteSpace(transaction.CounterpartyName))
        {
            var counterpartyKey = transaction.Reason == "bank-transfer-out"
                ? "bank-ui-history-transfer-to"
                : "bank-ui-history-transfer-from";
            details.AddChild(new Label
            {
                Text = Loc.GetString(counterpartyKey,
                    ("name", transaction.CounterpartyName),
                    ("account", transaction.CounterpartyAccount ?? string.Empty)),
                StyleClasses = { "LabelSubText" },
                ClipText = true,
            });
        }
        // Keep the delta inside the details column. A separate trailing column
        // can be squeezed to zero width by long counterparty text in a narrow
        // cartridge window, which made outgoing amounts disappear.
        rowBox.AddChild(details);

        row.AddChild(rowBox);
        return row;
    }

    private static PanelContainer CreateMessagePanel(string messageKey)
    {
        var panel = new PanelContainer
        {
            StyleClasses = { VgStyleClass.PanelInset },
            VerticalAlignment = Control.VAlignment.Top,
        };
        panel.AddChild(new Label
        {
            Text = Loc.GetString(messageKey),
            StyleClasses = { "LabelSubText" },
            HorizontalAlignment = Control.HAlignment.Center,
            Margin = new Thickness(10),
        });
        return panel;
    }

    private static string FormatTime(TimeSpan time)
    {
        return time.TotalDays >= 1
            ? time.ToString(@"d\.hh\:mm")
            : time.ToString(@"hh\:mm");
    }

    private static string Mask(string accountId)
    {
        return BankAccountFormat.Mask(accountId);
    }

    private static string Reason(string reason)
    {
        return reason switch
        {
            "bank-deposit" => Loc.GetString("bank-ui-history-deposit"),
            "bank-withdraw" => Loc.GetString("bank-ui-history-withdraw"),
            "starting-payroll" => Loc.GetString("bank-ui-history-starting-payroll"),
            "payroll" => Loc.GetString("bank-ui-history-payroll"),
            "vending-purchase" => Loc.GetString("bank-ui-history-purchase"),
            "bank-transfer-out" => Loc.GetString("bank-ui-history-transfer-out"),
            "bank-transfer-in" => Loc.GetString("bank-ui-history-transfer-in"),
            _ => reason,
        };
    }
}
