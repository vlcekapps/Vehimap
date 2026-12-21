// SPDX-License-Identifier: GPL-3.0-or-later
using Vehimap.Domain.Models;

namespace Vehimap.Application.Abstractions;

public sealed class DataStoreConflictException() : IOException("The persisted dataset has changed. Reload before saving.");

public sealed class DataStoreFullException(Exception cause) : IOException("Storage capacity exhausted.", cause);

public interface IVehimapDataStore
{
    Task<VehimapDataSet> LoadAsync(VehimapDataRoot dataRoot, CancellationToken cancellationToken = default);

    Task SaveAsync(VehimapDataRoot dataRoot, VehimapDataSet dataSet, CancellationToken cancellationToken = default);
}
