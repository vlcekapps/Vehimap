// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.ViewModels.Workspaces;

namespace Vehimap.Desktop.Views.Workspaces;

public interface IWorkspaceView
{
    void FocusDefaultControl();
    bool TryRequestFocus(DesktopFocusTarget target);
}

public abstract class WorkspaceViewBase<TViewModel> : UserControl, IWorkspaceView
    where TViewModel : WorkspaceViewModelBase
{
    private TViewModel? _viewModel;
    private bool _allowEditing = true;

    protected TViewModel? ViewModel => _viewModel;

    // The shell and a separate workspace share the same VM events. The command can
    // switch tabs before requesting a dialog, so check the window, not the tab.
    protected Window? ActiveDialogOwner =>
        TopLevel.GetTopLevel(this) is Window { IsActive: true } owner ? owner : null;

    public bool AllowEditing
    {
        get => _allowEditing;
        set
        {
            if (_allowEditing == value)
            {
                return;
            }

            _allowEditing = value;
            OnAllowEditingChanged();
        }
    }

    protected WorkspaceViewBase()
    {
        DataContextChanged += OnDataContextChanged;
    }

    public void FocusDefaultControl()
    {
        var target = GetDefaultFocusTarget();
        if (target is not null)
        {
            RequestFocus(target.Value);
        }
    }

    public bool TryRequestFocus(DesktopFocusTarget target)
    {
        if (!SupportsFocusTarget(target))
        {
            return false;
        }

        RequestFocus(target);
        return true;
    }

    protected abstract DesktopFocusTarget? GetDefaultFocusTarget();

    protected abstract bool SupportsFocusTarget(DesktopFocusTarget target);

    protected abstract Control? ResolveFocusTarget(DesktopFocusTarget target);

    protected virtual void OnAllowEditingChanged()
    {
    }

    protected void RequestFocus(DesktopFocusTarget target)
    {
        Dispatcher.UIThread.Post(() =>
        {
            // Shared workspace events must not move focus into a disabled modal owner.
            if (!IsEffectivelyVisible || !IsEffectivelyEnabled || ResolveFocusTarget(target) is not { } control)
            {
                return;
            }

            if (control is ListBox listBox)
            {
                WorkspaceFocusHelpers.FocusListBox(listBox);
                return;
            }

            control.Focus(NavigationMethod.Unspecified, KeyModifiers.None);
        }, DispatcherPriority.Background);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.FocusRequested -= OnFocusRequested;
        }

        _viewModel = DataContext as TViewModel;
        if (_viewModel is not null)
        {
            _viewModel.FocusRequested += OnFocusRequested;
        }
    }

    private void OnFocusRequested(DesktopFocusTarget target)
    {
        if (SupportsFocusTarget(target))
        {
            RequestFocus(target);
        }
    }
}
