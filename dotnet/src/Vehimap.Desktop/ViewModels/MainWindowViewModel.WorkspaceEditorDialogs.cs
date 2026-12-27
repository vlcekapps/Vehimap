// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private DesktopFocusTarget? _nextWorkspaceEditorReturnFocusTarget;

    internal event EventHandler<WorkspaceEditorDialogRequest>? WorkspaceEditorDialogRequested;

    internal void SetNextWorkspaceEditorReturnFocusTarget(DesktopFocusTarget target)
    {
        _nextWorkspaceEditorReturnFocusTarget = target;
    }

    private void RequestWorkspaceEditorDialog(WorkspaceEditorKind kind, DesktopFocusTarget defaultReturnFocusTarget)
    {
        var returnFocusTarget = _nextWorkspaceEditorReturnFocusTarget ?? defaultReturnFocusTarget;
        _nextWorkspaceEditorReturnFocusTarget = null;
        WorkspaceEditorDialogRequested?.Invoke(this, new WorkspaceEditorDialogRequest(kind, returnFocusTarget));
    }

    // Saving rebuilds all projections. Match fresh rows by identity rather
    // than trying to refocus a container from before the dialog opened.
    internal Action CaptureEditorReturn(DesktopFocusTarget target)
    {
        var audit = AuditWorkspace.SelectedDashboardAuditItem;
        var costId = CostWorkspace.SelectedDashboardCostVehicle?.VehicleId;
        var timeline = DashboardWorkspace.SelectedDashboardTimelineItem;
        return () =>
        {
            var focus = target;
            switch (target)
            {
                case DesktopFocusTarget.DashboardTimelineList:
                    SelectedVehicleTabIndex = DashboardTabIndex;
                    if (timeline is not null)
                        DashboardWorkspace.SelectedDashboardTimelineItem = FindTimelineItem(DashboardUpcomingTimeline, timeline)
                            ?? DashboardUpcomingTimeline.FirstOrDefault();
                    if (DashboardUpcomingTimeline.Count == 0) focus = DesktopFocusTarget.SelectedVehicleTabHeader;
                    break;
                case DesktopFocusTarget.DashboardCostList:
                case DesktopFocusTarget.CostList:
                    var inDashboard = target == DesktopFocusTarget.DashboardCostList;
                    SelectedVehicleTabIndex = inDashboard ? DashboardTabIndex : CostTabIndex;
                    var costs = inDashboard ? CostVehicles : CostWorkspace.VisibleCostVehicles;
                    CostWorkspace.SelectedDashboardCostVehicle = costs.FirstOrDefault(row => row.VehicleId == costId)
                        ?? costs.FirstOrDefault();
                    if (costs.Count == 0) focus = inDashboard ? DesktopFocusTarget.SelectedVehicleTabHeader : DesktopFocusTarget.CostSearch;
                    break;
                case DesktopFocusTarget.DashboardAuditList:
                case DesktopFocusTarget.AuditList:
                    var dashboardAudit = target == DesktopFocusTarget.DashboardAuditList;
                    SelectedVehicleTabIndex = dashboardAudit ? DashboardTabIndex : AuditTabIndex;
                    var issues = dashboardAudit ? DashboardAuditItems : AuditWorkspace.VisibleAuditItems;
                    AuditWorkspace.SelectedDashboardAuditItem = AuditItemViewModel.FindIssue(issues, audit)
                        ?? issues.FirstOrDefault();
                    if (issues.Count == 0) focus = dashboardAudit ? DesktopFocusTarget.SelectedVehicleTabHeader : DesktopFocusTarget.AuditSearch;
                    break;
            }
            RequestWorkspaceFocus(focus);
        };
    }
}
