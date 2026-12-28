// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Vehimap.Desktop.ViewModels;
using Vehimap.Desktop.ViewModels.Workspaces;

namespace Vehimap.Desktop.Views.Workspaces;

public partial class ReminderWorkspaceView : WorkspaceViewBase<ReminderWorkspaceViewModel>
{
    public ReminderWorkspaceView()
    {
        AvaloniaXamlLoader.Load(this);
    }

    protected override DesktopFocusTarget? GetDefaultFocusTarget() =>
        DesktopFocusTarget.ReminderList;

    protected override bool SupportsFocusTarget(DesktopFocusTarget target) =>
        target is DesktopFocusTarget.ReminderSearch
            or DesktopFocusTarget.ReminderList;

    protected override Control? ResolveFocusTarget(DesktopFocusTarget target) =>
        target switch
        {
            DesktopFocusTarget.ReminderSearch => this.FindControl<TextBox>("ReminderSearchBox"),
            DesktopFocusTarget.ReminderList => this.FindControl<ListBox>("ReminderListBox"),
            _ => null
        };
}
