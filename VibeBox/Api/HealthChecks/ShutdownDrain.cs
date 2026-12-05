using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Api.HealthChecks;

/// <summary>
/// Graceful shutdown behind a load balancer (SCALING.md, D13). When the host is asked to stop, readiness
/// turns unhealthy at once and the instance keeps serving for <c>Shutdown:DrainDelaySeconds</c>, so the
/// proxy's active health check takes it out of rotation first. Only then does SignalR close its
/// connections: clients that reconnect at once reach another instance instead of the stopping one.
/// </summary>
public sealed class ShutdownDrain : IHealthCheck
{
    private readonly TimeSpan _delay;
    private readonly ILogger<ShutdownDrain> _logger;
    private volatile bool _draining;

    public ShutdownDrain(
        IConfiguration configuration,
        ILogger<ShutdownDrain> logger)
    {
        _delay = TimeSpan.FromSeconds(configuration.GetValue("Shutdown:DrainDelaySeconds", 0));
        _logger = logger;
    }

    /// <summary>
    /// Runs as an <see cref="IHostApplicationLifetime.ApplicationStopping"/> callback. Those callbacks are
    /// synchronous and run in reverse registration order, so blocking here holds back the callbacks
    /// registered earlier (SignalR closing its connections) and the server stop.
    /// </summary>
    public void Drain()
    {
        _draining = true;

        if (_delay <= TimeSpan.Zero)
            return;

        _logger.LogInformation("Draining for {DrainDelay} before shutting down.", _delay);
        Thread.Sleep(_delay);
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_draining
            ? new HealthCheckResult(context.Registration.FailureStatus, "The instance is shutting down.")
            : HealthCheckResult.Healthy());
    }
}
