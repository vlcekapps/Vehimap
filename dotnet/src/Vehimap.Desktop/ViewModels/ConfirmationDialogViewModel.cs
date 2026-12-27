// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Desktop.ViewModels;

public sealed record ConfirmationDialogViewModel(
    string Title,
    string Message,
    string? ConfirmLabel,
    string CancelLabel)
{
    public bool RequiresDecision => ConfirmLabel is not null;
    public string? NoticeMessageName { get; init; }
}
