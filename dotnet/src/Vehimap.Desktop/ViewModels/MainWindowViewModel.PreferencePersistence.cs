// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Domain.Models;

namespace Vehimap.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly SemaphoreSlim _preferencePersistGate = new(1, 1);
    private bool _suppressPreferencePersistence;
    internal Task PendingPreferenceSave { get; private set; } = Task.CompletedTask;

    private void PersistPreferenceSettingsAsync(Action<VehimapSettings> updateSettings, string failurePrefix)
    {
        if (!_session.IsLoaded || _suppressPreferencePersistence || IsWritingEvidence)
        {
            return;
        }

        PendingPreferenceSave = PersistPreferenceSettingsCoreAsync(updateSettings, failurePrefix);
    }

    private IDisposable SuppressPreferencePersistence()
    {
        var previous = _suppressPreferencePersistence;
        _suppressPreferencePersistence = true;
        return new PreferencePersistenceSuppressionScope(this, previous);
    }

    private async Task PersistPreferenceSettingsCoreAsync(Action<VehimapSettings> updateSettings, string failurePrefix)
    {
        var source = _dataSet;
        await _preferencePersistGate.WaitAsync().ConfigureAwait(true);
        try
        {
            if (!_session.IsLoaded || IsWritingEvidence || !ReferenceEquals(source, _dataSet))
            {
                return;
            }

            try
            {
                await _session.PersistSettingsMutationAsync(updateSettings, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                if (ReferenceEquals(source, _dataSet)) ShellStatus = LO("Persistence.SaveCancelled");
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(source, _dataSet)) ShellStatus = $"{failurePrefix} {UserFacingError(ex)}";
            }
        }
        finally
        {
            _preferencePersistGate.Release();
        }
    }

    private sealed class PreferencePersistenceSuppressionScope(
        MainWindowViewModel owner,
        bool previousValue) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            owner._suppressPreferencePersistence = previousValue;
            _disposed = true;
        }
    }
}
