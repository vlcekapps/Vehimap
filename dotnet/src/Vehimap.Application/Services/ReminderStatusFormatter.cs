// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Application.Abstractions;
using Vehimap.Application.Models;

namespace Vehimap.Application.Services;

public static class ReminderStatusFormatter
{
    public static string Format(DateOnly? dueDate, DateOnly today, IAppLocalizer localizer,
        IAppPluralizationService plurals, AppCulturePreferences culture)
    {
        if (dueDate is not { } date)
        {
            return localizer.GetString("Reminder.Status.NoUsableDate");
        }

        var days = date.DayNumber - today.DayNumber;
        return days switch
        {
            < 0 => plurals.Format(localizer, culture, "Reminder.Status.Overdue", -days, -days),
            0 => localizer.GetString("Reminder.Status.Today"),
            1 => localizer.GetString("Reminder.Status.Tomorrow"),
            _ => plurals.Format(localizer, culture, "Reminder.Status.InDays", days, days)
        };
    }
}
