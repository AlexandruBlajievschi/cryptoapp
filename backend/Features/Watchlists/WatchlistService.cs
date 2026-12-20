using System.Data;
using System.Security.Claims;
using backend.Features.Markets;
using backend.Features.Watchlists.AddCoin;
using backend.Features.Watchlists.Entities;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace backend.Features.Watchlists;

public class WatchlistService(AppDbContext db, MarketService market)
{
    public const int FreeCoinLimit = 10;

    private IQueryable<Watchlist> OwnedDefault(string userId) =>
        db.Watchlists.Where(list => list.UserId == userId && list.IsDefault);

    public async Task<Watchlist?> GetDefaultAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return null;

        return await OwnedDefault(userId).AsNoTracking()
            .Include(list => list.Items.OrderBy(item => item.Id))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<AddCoinResult> AddCoinAsync(string userId, int id, int coinId, CancellationToken ct)
    {
        // Avoid a provider call for a request we can already reject.
        var rejection = await CheckAdditionAsync(userId, id, coinId, ct);
        if (rejection.HasValue) return rejection.Value;
        if (await market.GetCoinByIdAsync(ct, coinId) is null) return AddCoinResult.CoinMissing;

        try
        {
            return await InsertUnderLockAsync(userId, id, coinId, ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
               { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_WatchlistItems_WatchlistId_CmcCoinId" })
        {
            // The unique index also protects against writers outside this API.
            return AddCoinResult.Duplicate;
        }
        catch (Exception error) when (error.GetBaseException() is PostgresException
               { SqlState: PostgresErrorCodes.DeadlockDetected })
        {
            return AddCoinResult.Busy;
        }
    }

    private async Task<AddCoinResult> InsertUnderLockAsync(string userId, int id, int coinId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var locked = await db.Database.SqlQuery<int>($"""
            SELECT "Id" FROM "Watchlists"
            WHERE "Id" = {id} AND "UserId" = {userId} AND "IsDefault"
            FOR UPDATE
            """).ToListAsync(ct);
        if (locked.Count == 0) return AddCoinResult.WatchlistMissing;

        // A separate statement gets a fresh snapshot after waiting for another writer.
        var rejection = await CheckAdditionAsync(userId, id, coinId, ct);
        if (rejection.HasValue) return rejection.Value;

        db.WatchlistItems.Add(new WatchlistItem { WatchlistId = id, CmcCoinId = coinId });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AddCoinResult.Added;
    }

    private async Task<AddCoinResult?> CheckAdditionAsync(string userId, int id, int coinId, CancellationToken ct)
    {
        var state = await OwnedDefault(userId).Where(list => list.Id == id)
            .Select(list => new
            {
                Duplicate = list.Items.Any(item => item.CmcCoinId == coinId),
                Count = list.Items.Count
            }).SingleOrDefaultAsync(ct);
        if (state is null) return AddCoinResult.WatchlistMissing;
        if (state.Duplicate) return AddCoinResult.Duplicate;
        if (state.Count >= FreeCoinLimit) return AddCoinResult.Full;
        return null;
    }

    public async Task<bool> RemoveCoinAsync(string userId, int id, int coinId, CancellationToken ct)
    {
        var owned = OwnedDefault(userId);
        var deleted = await db.WatchlistItems
            .Where(item => item.WatchlistId == id && item.CmcCoinId == coinId &&
                owned.Any(list => list.Id == item.WatchlistId))
            .ExecuteDeleteAsync(ct);
        return deleted == 1;
    }
}
