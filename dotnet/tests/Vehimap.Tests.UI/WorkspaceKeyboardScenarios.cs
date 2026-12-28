// SPDX-License-Identifier: GPL-3.0-or-later
using OpenQA.Selenium;
using Xunit;
using static Vehimap.Tests.UI.IsolatedUiData;

namespace Vehimap.Tests.UI;

internal static class WorkspaceKeyboardScenarios
{
    public static void SelectVehicleWithEntries(DesktopAppiumTestSession session)
    {
        session.WaitForMainWindowForeground();
        session.ReplaceTextByAccessibilityId("VehicleSearchBox", "Milena");
        Assert.StartsWith("Milena,", session.GetSelectedListItem("VehicleListBox").GetAttribute("Name"));
    }

    public static void OpenSelectedCostVehicle(DesktopAppiumTestSession session)
    {
        session.WaitForMainWindowForeground();
        session.ClickByAccessibilityId("CostTabButton");
        session.TabTo("CostSearchBox");
        session.SendKeysToActiveElement(Keys.Tab);
        session.WaitForPopulatedListFocus("CostListBox");
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        session.WaitForFocusedAutomationId(12, "CostSearchBox");
        session.SendKeysToActiveElement(Keys.Tab);
        session.WaitForPopulatedListFocus("CostListBox");
        session.SendKeysToActiveElement(Keys.Enter);
        Assert.NotNull(session.WaitForElementByAccessibilityId("OpenVehicleDetailWindowButton"));
    }

    public static void CancelReminder(DesktopAppiumTestSession session)
    {
        SelectVehicleWithEntries(session);
        session.ClickByAccessibilityId("ReminderTabButton");
        session.ClickByAccessibilityId("OpenReminderWindowButton");
        session.WithinWindow("RemindersWindow");
        session.WaitForPopulatedListFocus("ReminderListBox");
        session.ClickByAccessibilityId("CreateReminderButton");
        session.WithinWindow("ReminderEditorWindow");
        session.ReplaceFocusedText("ReminderEditorTitleBox", "Rozpracovaná připomínka");
        session.ClickByAccessibilityId("CancelReminderButton");
        session.WaitForElementToDisappearByAccessibilityId("CancelReminderButton");
        session.WithinWindow("RemindersWindow");
        Assert.True(session.IsEnabledByAccessibilityId("CloseRemindersWindowButton"));
        session.WaitForPopulatedListFocus("ReminderListBox");
        session.SendKeysToActiveElement(Keys.Shift + Keys.Tab);
        session.WaitForFocusedAutomationId(12, "ReminderSortDescendingCheckBox");
        session.SendKeysToActiveElement(Keys.Tab);
        session.WaitForPopulatedListFocus("ReminderListBox");
        Assert.DoesNotContain(ReadPersistedData(session).Reminders,
            item => item.Title == "Rozpracovaná připomínka");
    }

    public static void CreateVehicleAndDismissBundle(DesktopAppiumTestSession session, string name, bool useShortcut)
    {
        session.WaitForMainWindowForeground();
        var before = ReadPersistedData(session);
        session.ClickByAccessibilityId("DetailTabButton");
        session.ClickByAccessibilityId("OpenVehicleDetailWindowButton");
        session.WithinWindow("VehicleDetailWindow");
        session.ClickByAccessibilityId("CreateVehicleButton");
        session.WithinWindow("VehicleEditorWindow");
        Assert.Equal("Název vozidla", session.GetNameByAccessibilityId("VehicleEditorNameBox"));
        Assert.Equal("Kategorie vozidla", session.GetNameByAccessibilityId("VehicleEditorCategoryBox"));
        session.ReplaceFocusedText("VehicleEditorNameBox", name);
        session.TabTo("VehicleEditorMakeModelBox", 2);
        session.ReplaceFocusedText("VehicleEditorMakeModelBox", "Test model");
        SelectFirstValue("VehicleEditorStateBox");
        session.TabTo("VehicleEditorNextTkBox", 2);
        session.ReplaceFocusedText("VehicleEditorNextTkBox", "12.12.2099");
        SelectFirstValue("VehicleEditorPowertrainBox");
        session.TabTo("VehicleEditorNoteBox", 5);
        session.ReplaceFocusedText("VehicleEditorNoteBox", "Vytvořeno UI testem");
        if (useShortcut) session.SendKeysToActiveElement(Keys.Control + "s");
        else session.ClickByAccessibilityId("SaveVehicleButton");

        session.WithinWindow("VehicleStarterBundleWindow");
        session.WaitForPopulatedListFocus("BundleItemsListBox");
        var summary = session.GetNameByAccessibilityId("BundleSummaryText");
        Assert.Contains("Servis", summary);
        Assert.Contains("Doklady", summary);
        Assert.Contains("Připomínky", summary);
        Assert.NotNull(session.WaitForElementByAccessibilityId("ApplyBundleButton"));
        session.ClickByAccessibilityId("CancelBundleButton");
        session.WaitForElementToDisappearByAccessibilityId("CancelBundleButton");
        session.WithinWindow("VehicleDetailWindow");
        var after = ReadPersistedData(session);
        Assert.Equal(before.Vehicles.Count + 1, after.Vehicles.Count);
        var vehicle = Assert.Single(after.Vehicles, v => v.Name == name);
        Assert.Equal("12.12.2099", vehicle.NextTk);
        Assert.Equal("Test model", vehicle.MakeModel);
        Assert.Equal("Vytvořeno UI testem", vehicle.VehicleNote);
        var meta = Assert.Single(after.VehicleMetaEntries, v => v.VehicleId == vehicle.Id);
        Assert.Equal("Běžný provoz", meta.State);
        Assert.Equal("Benzín", meta.Powertrain);
        Assert.Equal(before.Reminders, after.Reminders);
        Assert.Equal(before.MaintenancePlans, after.MaintenancePlans);
        Assert.Equal(before.Records, after.Records);
        session.ClickByAccessibilityId("CloseVehicleDetailWindowButton");

        void SelectFirstValue(string field)
        {
            session.TabTo(field, 4);
            session.SendKeysToActiveElement(Keys.ArrowDown);
            session.WaitUntilCondition(() => session.GetExpandCollapseStateByAccessibilityId(field) == "Expanded", field);
            session.SendKeysToActiveElement(Keys.Home);
            session.SendKeysToActiveElement(Keys.ArrowDown);
            session.SendKeysToActiveElement(Keys.Enter);
            session.WaitForFocusedAutomationId(12, field);
        }
    }
}
