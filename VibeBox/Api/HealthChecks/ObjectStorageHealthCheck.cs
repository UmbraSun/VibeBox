using Application.Common.Interfaces;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Api.HealthChecks;

public sealed class ObjectStorageHealthCheck : IHealthCheck
{
    private readonly IObjectStorageService? _objectStorage;

    // Storage is registered only when its settings are complete, so it may be absent.
    public ObjectStorageHealthCheck(IObjectStorageService? objectStorage = null)
    {
        _objectStorage = objectStorage;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_objectStorage is null)
        {
            return new HealthCheckResult(
                context.Registration.FailureStatus,
                "Object storage is not configured.");
        }

        try
        {
            await _objectStorage.EnsureAvailableAsync(cancellationToken);

            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new HealthCheckResult(
                context.Registration.FailureStatus,
                "Object storage is unreachable.",
                exception);
        }
    }
}
