using Application.Common.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public sealed class StorageDeletionOutboxRepository
    : IStorageDeletionOutboxRepository
{
    private readonly ApplicationDbContext _context;

    public StorageDeletionOutboxRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    // One statement picks and locks the oldest due message. SKIP LOCKED makes concurrent workers (one per API
    // instance) take different messages instead of racing for the same one, so a lost race never looks like an
    // empty outbox. The row lock lasts only for this statement; LockedUntilUtc/LockId guard the processing.
    private const string ClaimSql = """
        UPDATE storage_deletion_outbox
        SET "LockedUntilUtc" = {1}, "LockId" = {2}, "Attempts" = "Attempts" + 1
        WHERE "Id" = (
            SELECT "Id" FROM storage_deletion_outbox
            WHERE "ProcessedAtUtc" IS NULL
              AND "NextAttemptAtUtc" <= {0}
              AND ("LockedUntilUtc" IS NULL OR "LockedUntilUtc" <= {0})
            ORDER BY "CreatedAtUtc"
            LIMIT 1
            FOR UPDATE SKIP LOCKED)
        RETURNING *
        """;

    public async Task<StorageDeletionOutboxMessage?> TryClaimNextAsync(
        DateTime now,
        DateTime lockUntil,
        CancellationToken cancellationToken)
    {
        var claimed = await _context.StorageDeletionOutboxMessages
            .FromSqlRaw(ClaimSql, now, lockUntil, Guid.NewGuid())
            .AsNoTracking()
            .AsAsyncEnumerable()
            .ToListAsync(cancellationToken);

        return claimed.SingleOrDefault();
    }

    public async Task<bool> MarkAsProcessedAsync(
        Guid id,
        Guid lockId,
        DateTime processedAtUtc,
        CancellationToken cancellationToken)
    {
        var updated = await _context.StorageDeletionOutboxMessages
            .Where(x => x.Id == id && x.LockId == lockId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.ProcessedAtUtc, processedAtUtc)
                    .SetProperty(x => x.LockedUntilUtc, (DateTime?)null)
                    .SetProperty(x => x.LockId, (Guid?)null)
                    .SetProperty(x => x.LastError, (string?)null),
                cancellationToken);

        return updated > 0;
    }

    public async Task<bool> MarkAsFailedAsync(
        Guid id,
        Guid lockId,
        DateTime nextAttemptAtUtc,
        string error,
        CancellationToken cancellationToken)
    {
        var updated = await _context.StorageDeletionOutboxMessages
            .Where(x => x.Id == id && x.LockId == lockId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.NextAttemptAtUtc, nextAttemptAtUtc)
                    .SetProperty(x => x.LockedUntilUtc, (DateTime?)null)
                    .SetProperty(x => x.LockId, (Guid?)null)
                    .SetProperty(x => x.LastError, error.Length > 2000
                        ? error[..2000]
                        : error),
                cancellationToken);

        return updated > 0;
    }
}