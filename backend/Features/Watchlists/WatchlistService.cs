using backend.Features.Billing;
using backend.Features.Watchlists.Contracts;
using System.Data;
using System.Security.Claims;
using backend.Features.Markets;
using backend.Features.Watchlists.AddCoin;
using backend.Features.Watchlists.Entities;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace backend.Features.Watchlists;

public class WatchlistService(AppDbContext db, MarketService market, BillingService billing)
{
    private sealed record PlanLimits(int Lists, int Coins)
    {
        public static readonly PlanLimits Free = new(1, 10);
        public static readonly PlanLimits Premium = new(5, 50);
    }

    private async Task<PlanLimits> LimitsAsync(string userId, CancellationToken ct) =>
        (await billing.GetEntitlementsAsync(userId, ct)).IsPremium ? PlanLimits.Premium : PlanLimits.Free;

    private IQueryable<Watchlist> Accessible(string userId, PlanLimits limits) =>
        db.Watchlists.Where(list => list.UserId == userId && (list.IsDefault || limits.Lists > 1));

    public async Task<WatchlistDto[]> GetAsync(string userId, CancellationToken ct)
    {
        var limits = await LimitsAsync(userId, ct);
        return await Accessible(userId, limits).AsNoTracking()
            .OrderByDescending(list => list.IsDefault).ThenBy(list => list.Id)
            .Select(list => new WatchlistDto(list.Id, list.Name, list.IsDefault,
                list.Items.OrderBy(item => item.Id).Select(item => item.CmcCoinId).ToArray(), limits.Coins))
            .ToArrayAsync(ct);
    }

    public async Task<WatchlistDto?> CreateAsync(string userId, string name, CancellationToken ct)
    {
        // Serialize creates per owner, including across API instances. The policy checks Premium access.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({userId}, 33))", ct);
        if (await db.Watchlists.CountAsync(list => list.UserId == userId, ct) >= PlanLimits.Premium.Lists)
            return null;

        var list = new Watchlist { UserId = userId, Name = name.Trim() };
        db.Watchlists.Add(list);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new WatchlistDto(list.Id, list.Name, false, [], PlanLimits.Premium.Coins);
    }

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
            WHERE "Id" = {id} AND "UserId" = {userId}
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
        var limits = await LimitsAsync(userId, ct);
        var state = await Accessible(userId, limits).Where(list => list.Id == id)
            .Select(list => new
            {
                Duplicate = list.Items.Any(item => item.CmcCoinId == coinId),
                Count = list.Items.Count
            }).SingleOrDefaultAsync(ct);
        if (state is null) return AddCoinResult.WatchlistMissing;
        if (state.Duplicate) return AddCoinResult.Duplicate;
        if (state.Count >= limits.Coins) return AddCoinResult.Full;
        return null;
    }

    public async Task<bool> RemoveCoinAsync(string userId, int id, int coinId, CancellationToken ct)
    {
        var owned = Accessible(userId, await LimitsAsync(userId, ct));
        var deleted = await db.WatchlistItems
            .Where(item => item.WatchlistId == id && item.CmcCoinId == coinId &&
                owned.Any(list => list.Id == item.WatchlistId))
            .ExecuteDeleteAsync(ct);
        return deleted == 1;
    }
}
