using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using Robust.Client.UserInterface;

namespace Content.Client.CartridgeLoader;

/// <summary>
/// A BUI for cartridge loaders like the PDA. Wraps <see cref="UIFragment"/> for each app/menu.
/// </summary>
/// <seealso cref="CartridgeLoaderComponent"/>
public abstract class CartridgeLoaderBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private EntityUid? _activeProgram;

    [ViewVariables]
    private UIFragment? _activeCartridgeUI;

    [ViewVariables]
    private Control? _activeUiFragment;

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not CartridgeLoaderUiState loaderUiState)
        {
            _activeCartridgeUI?.UpdateState(state);
            return;
        }

        // TODO move this to a component state and ensure the net ids.
        var programs = GetCartridgeComponents(EntMan.GetEntityList(loaderUiState.Programs));
        UpdateAvailablePrograms(programs);

        var activeUI = EntMan.GetEntity(loaderUiState.ActiveUI);

        var ui = RetrieveCartridgeUI(activeUI, setup: false);
        var comp = RetrieveCartridgeComponent(activeUI);
        var control = ui?.GetUIFragmentRoot();

        // Reuse the already-attached fragment only while the same cartridge stays
        // selected. Comparing types alone is unsafe: a stale fragment from a
        // previous session or from another cartridge of the same type could be
        // mistaken for the current one. Do NOT call Setup again on true reuse: it
        // would recreate the fragment and orphan the one visible on screen.
        if (_activeProgram == activeUI
            && _activeUiFragment is not null
            && control is not null
            && _activeUiFragment.GetType() == control.GetType())
        {
            // The PDA UI state and the cartridge state share the same BUI state
            // slot, so a PdaUpdateState can overwrite the cartridge's own state
            // before it reaches the client (e.g. right after a power cycle).
            // Re-request the state so the server pushes it again and the
            // fragment is always fully populated.
            if (_activeProgram.HasValue)
                SendCartridgeUiReadyEvent(_activeProgram.Value);

            return;
        }

        _activeProgram = activeUI;

        if (ui is not null)
            ui.Setup(this, activeUI);
        control = ui?.GetUIFragmentRoot();

        if (_activeUiFragment is not null)
            DetachCartridgeUI(_activeUiFragment);

        if (control is not null && _activeProgram.HasValue)
        {
            AttachCartridgeUI(control, Loc.GetString(comp?.ProgramName ?? "default-program-name"));
            SendCartridgeUiReadyEvent(_activeProgram.Value);
        }

        _activeCartridgeUI = ui;
        _activeUiFragment?.Orphan();
        _activeUiFragment = control;
    }

    protected void ActivateCartridge(EntityUid cartridgeUid)
    {
        var message = new CartridgeLoaderUiMessage(EntMan.GetNetEntity(cartridgeUid), CartridgeUiMessageAction.Activate);
        SendPredictedMessage(message);
    }

    protected void DeactivateActiveCartridge()
    {
        if (!_activeProgram.HasValue)
            return;

        var message = new CartridgeLoaderUiMessage(EntMan.GetNetEntity(_activeProgram.Value), CartridgeUiMessageAction.Deactivate);
        SendPredictedMessage(message);
    }

    protected void InstallCartridge(EntityUid cartridgeUid)
    {
        var message = new CartridgeLoaderUiMessage(EntMan.GetNetEntity(cartridgeUid), CartridgeUiMessageAction.Install);
        SendPredictedMessage(message);
    }

    protected void UninstallCartridge(EntityUid cartridgeUid)
    {
        var message = new CartridgeLoaderUiMessage(EntMan.GetNetEntity(cartridgeUid), CartridgeUiMessageAction.Uninstall);
        SendPredictedMessage(message);
    }

    private List<(EntityUid, CartridgeComponent)> GetCartridgeComponents(List<EntityUid> programs)
    {
        var components = new List<(EntityUid, CartridgeComponent)>();

        foreach (var program in programs)
        {
            var component = RetrieveCartridgeComponent(program);
            if (component is not null)
                components.Add((program, component));
        }

        return components;
    }

    /// <summary>
    /// The implementing ui needs to add the passed ui fragment as a child to itself
    /// </summary>
    protected abstract void AttachCartridgeUI(Control cartridgeUIFragment, string? title);

    /// <summary>
    /// The implementing ui needs to remove the passed ui from itself
    /// </summary>
    protected abstract void DetachCartridgeUI(Control cartridgeUIFragment);

    protected abstract void UpdateAvailablePrograms(List<(EntityUid, CartridgeComponent)> programs);

    // VG-Tweak Start: сброс активного картриджа при пересоздании окна.
    // Фрагменты принадлежат BUI через CreateDisposableControl, поэтому
    // отсоединяем их, а не освобождаем вручную. Окно PDA могло уже
    // освободить дочерний фрагмент, поэтому проверяем Disposed.
    protected void ResetActiveCartridgeUi()
    {
        if (_activeUiFragment is { Disposed: false })
            _activeUiFragment.Orphan();

        _activeProgram = null;
        _activeCartridgeUI = null;
        _activeUiFragment = null;
    }
    // VG-Tweak End

    protected CartridgeComponent? RetrieveCartridgeComponent(EntityUid? cartridgeUid)
    {
        return EntMan.GetComponentOrNull<CartridgeComponent>(cartridgeUid);
    }

    private void SendCartridgeUiReadyEvent(EntityUid cartridgeUid)
    {
        var message = new CartridgeLoaderUiMessage(EntMan.GetNetEntity(cartridgeUid), CartridgeUiMessageAction.UIReady);
        SendMessage(message);
    }

    private UIFragment? RetrieveCartridgeUI(EntityUid? cartridgeUid, bool setup)
    {
        var component = EntMan.GetComponentOrNull<UIFragmentComponent>(cartridgeUid);
        if (setup)
            component?.Ui?.Setup(this, cartridgeUid);
        return component?.Ui;
    }
}
