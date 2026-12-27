// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.Views.Workspaces;

namespace Vehimap.Desktop.Views;

public partial class ServiceBookWindow : Window
{
    private ServiceBookWindowViewModel? _viewModel;

    public ServiceBookWindow()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += OnDataContextChanged;
        Opened += OnOpened;
        AddHandler(InputElement.KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Bubble);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
        }

        _viewModel = DataContext as ServiceBookWindowViewModel;
        if (_viewModel is not null)
        {
            _viewModel.CloseRequested += OnCloseRequested;
        }
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(FocusFirstLogicalControl, DispatcherPriority.Loaded);
    }

    private void OnCloseRequested() => Close();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnSectionFocus(object? sender, FocusChangedEventArgs e)
    {
        // All three lists share Open. Tab into a different section must not open the old row.
        if (sender is not ListBox { ItemCount: > 0 } list || e.NavigationMethod != NavigationMethod.Tab)
            return;

        if (e.Source is ListBoxItem row)
            row.IsSelected = true;
        else if (list.SelectedItem is null)
            list.SelectedIndex = 0;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Close();
        }
    }

    private void FocusFirstLogicalControl()
    {
        var candidates = new[]
        {
            "ServiceBookHistoryListBox",
            "ServiceBookMaintenanceListBox",
            "ServiceBookRecordListBox",
            "ExportServiceBookHtmlButton",
            "CloseServiceBookWindowButton"
        };

        foreach (var candidate in candidates)
        {
            if (this.FindControl<Control>(candidate) is not { } control || !control.IsVisible || !control.IsEnabled)
            {
                continue;
            }

            if (control is ListBox { ItemCount: > 0 } listBox)
            {
                if (WorkspaceFocusHelpers.FocusListBox(listBox))
                {
                    return;
                }
            }
            else if (control.Focus(NavigationMethod.Tab, KeyModifiers.None)
                     || control.Focus(NavigationMethod.Unspecified, KeyModifiers.None))
            {
                return;
            }
        }
    }
}
