using backend.Features.Billing;
using backend.Features.Markets;
using backend.Features.Markets.Contracts;
using backend.Features.Markets.Exceptions;
using backend.Features.Portfolio.Contracts;
using backend.Features.Portfolio.CreateTransaction;
using backend.Features.Portfolio.Entities;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Portfolio;

public enum TradeFailure { UnknownCoin, UnavailablePrice, InsufficientHoldings }

public class PortfolioService(AppDbContext db, MarketService market, TimeProvider clock, BillingService billing)
{
    public async Task<TransactionPageDto> GetHistoryAsync(string userId, int page, int limit, CancellationToken ct)
    {
        // Fetch one extra row to determine whether there is another page without counting the entire ledger.
        var rows = await db.VirtualPortfolios.AsNoTracking()
            .Where(p => p.UserId == userId)
            .SelectMany(p => p.Transactions)
            .OrderByDescending(t => t.OccurredAtUtc).ThenByDescending(t => t.Id)
            .Skip((page - 1) * limit).Take(limit + 1)
            .Select(t => new TransactionDto(t.Id, t.CmcCoinId, t.Side.ToString(), t.Quantity,
                t.UnitPriceUsd, t.OccurredAtUtc, t.CoinName, t.CoinSymbol))
            .ToListAsync(ct);
        return new TransactionPageDto(rows.Take(limit).ToArray(), page, limit, rows.Count > limit);
    }

    public IAsyncEnumerable<VirtualTransaction> ExportAsync(string userId) =>
        db.VirtualPortfolios.AsNoTracking().Where(p => p.UserId == userId)
            .SelectMany(p => p.Transactions)
            .OrderBy(t => t.OccurredAtUtc).ThenBy(t => t.Id)
            .AsAsyncEnumerable();

    public async Task<PortfolioDto> GetAsync(string userId, CancellationToken ct)
    {
        var trades = await db.VirtualPortfolios.AsNoTracking()
            .Where(p => p.UserId == userId)
            .SelectMany(p => p.Transactions)
            .ToListAsync(ct);
        var positions = PortfolioCalculator.OpenPositions(trades).ToArray();
        var holdings = new HoldingDto[positions.Length];

        // Limit concurrent cache misses while keeping the result ordered by coin ID.
        var options = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct };
        await Parallel.ForEachAsync(Enumerable.Range(0, positions.Length), options, async (i, token) =>
        {
            var position = positions[i];
            var quote = await GetQuoteAsync(position.CmcCoinId, token);
            holdings[i] = new HoldingDto(position.CmcCoinId,
                quote?.Name ?? position.CoinName, quote?.Symbol ?? position.CoinSymbol,
                position.Quantity, position.AverageBuyPriceUsd, quote?.PriceUsd, quote?.LastUpdatedUtc);
        });
        var portfolio = new PortfolioDto(holdings);
        return (await billing.GetEntitlementsAsync(userId, ct)).IsPremium
            ? PortfolioAnalyticsCalculator.Enrich(portfolio)
            : portfolio;
    }

    private async Task<CoinDto?> GetQuoteAsync(int coinId, CancellationToken ct)
    {
        try
        {
            var quote = await market.GetCoinByIdAsync(ct, coinId);
            return quote?.Value.PriceUsd > 0 ? quote.Value : null;
        }
        catch (MarketDataProviderException)
        {
            // A provider outage must not hide the user's recorded position.
            return null;
        }
    }

    public async Task<(TransactionDto? Trade, TradeFailure? Failure)> CreateAsync(
        string userId, CreateTransactionRequest request, CancellationToken ct)
    {
        var side = Enum.Parse<TransactionSide>(request.Side!);
        var quote = await market.GetCoinByIdAsync(ct, request.CmcCoinId);
        if (quote is null) return (null, TradeFailure.UnknownCoin);

        // Use the exact price that will be stored in numeric(28,16).
        var price = decimal.Round(quote.Value.PriceUsd, 16, MidpointRounding.AwayFromZero);
        if (price is <= 0 or >= 1_000_000_000_000m)
            return (null, TradeFailure.UnavailablePrice);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (side == TransactionSide.BUY)
        {
            // Simultaneous first buys share the unique owner record.
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "VirtualPortfolios" ("UserId", "QuoteCurrency")
                VALUES ({userId}, 'USD') ON CONFLICT ("UserId") DO NOTHING
                """, ct);
        }

        // All writers take this lock. The following balance query sees committed
        // trades from any writer we waited for under PostgreSQL READ COMMITTED.
        var portfolio = await db.VirtualPortfolios.FromSql($"""
            SELECT * FROM "VirtualPortfolios" WHERE "UserId" = {userId} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        if (portfolio is null) return (null, TradeFailure.InsufficientHoldings);

        if (side == TransactionSide.SELL)
        {
            var available = await db.VirtualTransactions
                .Where(t => t.PortfolioId == portfolio.Id && t.CmcCoinId == request.CmcCoinId)
                .SumAsync(t => t.Side == TransactionSide.BUY ? t.Quantity : -t.Quantity, ct);
            if (request.Quantity > available) return (null, TradeFailure.InsufficientHoldings);
        }

        var trade = new VirtualTransaction
        {
            PortfolioId = portfolio.Id,
            CmcCoinId = request.CmcCoinId,
            CoinName = quote.Value.Name,
            CoinSymbol = quote.Value.Symbol,
            Side = side,
            Quantity = request.Quantity,
            UnitPriceUsd = price,
            OccurredAtUtc = clock.GetUtcNow().UtcDateTime
        };
        db.VirtualTransactions.Add(trade);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (new TransactionDto(trade.Id, trade.CmcCoinId, trade.Side.ToString(),
            trade.Quantity, trade.UnitPriceUsd, trade.OccurredAtUtc, trade.CoinName, trade.CoinSymbol), null);
    }
}
