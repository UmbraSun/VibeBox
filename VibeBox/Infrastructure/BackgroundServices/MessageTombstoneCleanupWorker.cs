using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.BackgroundServices;

/// <summary>
/// Deletes message tombstones older than the retention period. Clients whose cursor is older than
/// <see cref="Retention"/> reload the chat instead of catching up, so older tombstones are not needed.
/// </summary>
public sealed class MessageTombstoneCleanupWorker : BackgroundService
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MessageTombstoneCleanupWorker> _logger;

    public MessageTombstoneCleanupWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<MessageTombstoneCleanupWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var deleted = await context.Database.ExecuteSqlRawAsync(
                    """DELETE FROM message_tombstones WHERE "DeletedAtUtc" < now() - {0}""",
                    [Retention],
                    stoppingToken);

                if (deleted > 0)
                    _logger.LogInformation("Deleted {Count} expired message tombstones.", deleted);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "Message tombstone cleanup failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
