using backend.Features.Auth.Entities;
using backend.Features.Portfolio.Entities;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace backend.Test.Integration.Features.Portfolio;

public class VirtualPortfolioTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private static VirtualTransaction Trade(TransactionSide side) => new()
    {
        CmcCoinId = 1027,
        Side = side,
        Quantity = 0.1234567890123456m,
        UnitPriceUsd = 0.0000000000000001m,
        OccurredAtUtc = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc)
    };

    [Fact]
    public async Task HistoryPreservesOwnerCoinSidesDecimalsAndUtc()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = new AppUser();
        db.Users.Add(owner);
        var buy = Trade(TransactionSide.BUY);
        var sell = Trade(TransactionSide.SELL);
        sell.OccurredAtUtc = buy.OccurredAtUtc.AddMinutes(1);
        sell.UnitPriceUsd = 12345.6789012345678912m;
        db.VirtualPortfolios.Add(new VirtualPortfolio { UserId = owner.Id, Transactions = [buy, sell] });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var portfolio = await db.VirtualPortfolios.Include(p => p.Transactions).SingleAsync(p => p.UserId == owner.Id);
        Assert.Equal("USD", portfolio.QuoteCurrency);
        var history = portfolio.Transactions.OrderBy(t => t.OccurredAtUtc).ToArray();
        Assert.Equal(new[] { TransactionSide.BUY, TransactionSide.SELL }, history.Select(t => t.Side));
        Assert.All(history, t =>
        {
            Assert.Equal(1027, t.CmcCoinId);
            Assert.Equal(buy.Quantity, t.Quantity);
            Assert.Equal(DateTimeKind.Utc, t.OccurredAtUtc.Kind);
        });
        Assert.Equal(buy.OccurredAtUtc, history[0].OccurredAtUtc);
        Assert.Equal(sell.OccurredAtUtc, history[1].OccurredAtUtc);
        Assert.Equal(buy.UnitPriceUsd, history[0].UnitPriceUsd);
        Assert.Equal(sell.UnitPriceUsd, history[1].UnitPriceUsd);

        await db.Users.Where(u => u.Id == owner.Id).ExecuteDeleteAsync();
        Assert.Empty(await db.VirtualPortfolios.ToListAsync());
        Assert.Empty(await db.VirtualTransactions.ToListAsync());
    }

    private static async Task AssertRejected(AppDbContext db, string sqlState, string? constraint = null)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(sqlState, postgres.SqlState);
        if (constraint != null)
            Assert.Equal(constraint, postgres.ConstraintName);
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task DatabaseRequiresExistingOwnerUniquePortfolioAndExistingTradeParent()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = new AppUser();
        db.VirtualPortfolios.Add(new VirtualPortfolio { UserId = owner.Id });
        await AssertRejected(db, PostgresErrorCodes.ForeignKeyViolation);
        db.VirtualTransactions.Add(Trade(TransactionSide.BUY));
        await AssertRejected(db, PostgresErrorCodes.ForeignKeyViolation);

        db.Users.Add(owner);
        db.VirtualPortfolios.Add(new VirtualPortfolio { UserId = owner.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        db.VirtualPortfolios.Add(new VirtualPortfolio { UserId = owner.Id });
        await AssertRejected(db, PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task DatabaseRejectsInvalidTrades()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = new AppUser();
        db.Users.Add(owner);
        var portfolio = new VirtualPortfolio { UserId = owner.Id };
        db.VirtualPortfolios.Add(portfolio);
        await db.SaveChangesAsync();

        async Task Reject(Action<VirtualTransaction> change, string field)
        {
            var trade = Trade(TransactionSide.BUY);
            trade.PortfolioId = portfolio.Id;
            change(trade);
            db.VirtualTransactions.Add(trade);
            await AssertRejected(db, PostgresErrorCodes.CheckViolation, "CK_VirtualTransactions_" + field);
        }

        await Reject(t => t.Side = (TransactionSide)9, "Side");
        await Reject(t => t.CmcCoinId = 0, "Coin");
        await Reject(t => t.Quantity = -1, "Quantity");
        await Reject(t => t.UnitPriceUsd = 0, "Price");
    }

    [Fact]
    public async Task DowngradeAndReapplyPreservesAccounts()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = new AppUser();
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261220131148_AddDefaultWatchlists");
        Assert.True(await db.Users.AnyAsync(u => u.Id == owner.Id));
        await db.Database.MigrateAsync();
        Assert.Empty(await db.VirtualPortfolios.ToListAsync());
        Assert.Empty(await db.VirtualTransactions.ToListAsync());
    }
}
