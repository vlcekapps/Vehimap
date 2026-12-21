// SPDX-License-Identifier: GPL-3.0-or-later
using OpenQA.Selenium;
using Xunit;

namespace Vehimap.Tests.UI;

internal static class SettingsNavigationScenario
{
    internal static void OpenAtReminderDays(DesktopAppiumTestSession session)
    {
        session.ClickMenuItem("AppMenuRoot", "SettingsButton");
        Assert.Equal("LanguageOptionBox", session.WaitForFocusedAutomationId(12, "LanguageOptionBox"));
        // The reminder and backup sections can start below the visible viewport.
        TabThrough(session, "ThousandsSeparatorOptionBox", "DecimalSeparatorOptionBox",
            "DistanceUnitOptionBox", "VolumeUnitOptionBox", "CurrencyOptionBox", "TechnicalReminderDaysBox");
    }

    internal static void OpenAtDashboardToggle(DesktopAppiumTestSession session)
    {
        OpenAtReminderDays(session);
        TabThrough(session, "GreenCardReminderDaysBox", "MaintenanceReminderDaysBox",
            "MaintenanceReminderDistanceBox", "ShowDashboardOnLaunchCheckBox");
    }

    internal static void TabThrough(DesktopAppiumTestSession session, params string[] fields)
    {
        foreach (var field in fields)
        {
            session.SendKeysToActiveElement(Keys.Tab);
            Assert.Equal(field, session.WaitForFocusedAutomationId(12, field));
        }
    }
}
