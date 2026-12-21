// SPDX-License-Identifier: GPL-3.0-or-later
using OpenQA.Selenium;
using Xunit;

namespace Vehimap.Tests.UI;

internal static class ShellNavigationScenario
{
    internal static void VerifyTabOrder()
    {
        if (!DesktopAppiumTestSession.TryStart(out var startedSession, out var reason))
        {
            throw new InvalidOperationException(reason);
        }

        var session = startedSession!;
        using (session)
        {
            Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));
            session.WaitForMainWindowForeground();
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal("HideInactiveVehiclesCheckBox", session.WaitForFocusedAutomationId(12, "HideInactiveVehiclesCheckBox"));
            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));
            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal("DetailTabButton", session.WaitForFocusedAutomationId(12, "DetailTabButton"));
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal("VehicleListBox", session.WaitForFocusedAutomationId(12, "VehicleListBox"));

            // Reach the first filter without dropping it down. Clicking a ComboBox
            // opens its popup, where Shift+Tab does not test the shell tab order.
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal("HideInactiveVehiclesCheckBox", session.WaitForFocusedAutomationId(12, "HideInactiveVehiclesCheckBox"));
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal("VehicleSearchBox", session.WaitForFocusedAutomationId(12, "VehicleSearchBox"));
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal("VehicleStatusFilterBox", session.WaitForFocusedAutomationId(12, "VehicleStatusFilterBox"));
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            Assert.Equal("VehicleCategoryFilterBox", session.WaitForFocusedAutomationId(12, "VehicleCategoryFilterBox"));
            session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
            var previous = session.GetFocusedAutomationId();
            Assert.False(string.IsNullOrWhiteSpace(previous));
            Assert.NotEqual("VehicleCategoryFilterBox", previous);
            Assert.DoesNotContain(previous, new[] { "FileMenuRoot", "VehicleMenuRoot", "OverviewMenuRoot", "QuickActionsMenuRoot", "AppMenuRoot" });
        }
    }
}
