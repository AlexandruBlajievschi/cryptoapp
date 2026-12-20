using System.Security.Claims;
using backend.Features.Auth;
using backend.Features.Auth.Entities;
using backend.Features.Auth.Register;
using backend.Features.Watchlists;
using backend.Features.Watchlists.Entities;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace backend.Test.Integration.Features.Watchlists;

public class WatchlistTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private static ClaimsPrincipal Principal(string id) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "Test"));

    private static async Task<string> RegisterAsync(IServiceProvider services, string email)
    {
        var result = await services.GetRequiredService<AuthService>().RegisterAsync(new RegisterRequest
        {
            Email = email,
            Password = $"Test!9{Guid.NewGuid():N}"
        });
        Assert.True(result.Succeeded);
        var db = services.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    [Fact]
    public async Task DefaultLookupReturnsOnlyTheSignedInOwnersListAndItems()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        var service = services.GetRequiredService<WatchlistService>();
        var a = await RegisterAsync(services, "a@example.test");
        var b = await RegisterAsync(services, "b@example.test");
        var lists = await db.Watchlists.ToDictionaryAsync(w => w.UserId);
        Assert.Equal(2, lists.Count);
        lists[a].Items.Add(new WatchlistItem { CmcCoinId = 1 });
        lists[b].Items.Add(new WatchlistItem { CmcCoinId = 1027 });
        db.Watchlists.Add(new Watchlist { UserId = a, Name = "Another list" });
        await db.SaveChangesAsync();

        var first = await service.GetDefaultAsync(Principal(a), CancellationToken.None);
        var second = await service.GetDefaultAsync(Principal(b), CancellationToken.None);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(lists[a].Id, first.Id);
        Assert.Equal(lists[b].Id, second.Id);
        Assert.Equal(1, Assert.Single(first.Items).CmcCoinId);
        Assert.Equal(1027, Assert.Single(second.Items).CmcCoinId);
        Assert.Null(await service.GetDefaultAsync(new ClaimsPrincipal(), CancellationToken.None));
        Assert.Null(await service.GetDefaultAsync(Principal("unknown"), CancellationToken.None));
    }

    [Fact]
    public async Task UniqueIndexesPreventSecondDefaultAndRepeatedCoinWithinOneList()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = await RegisterAsync(scope.ServiceProvider, "owner@example.test");
        var original = await db.Watchlists.SingleAsync();
        original.Items.Add(new WatchlistItem { CmcCoinId = 1 });
        db.Watchlists.Add(new Watchlist
        {
            UserId = owner, Name = "Secondary", Items = [new WatchlistItem { CmcCoinId = 1 }]
        });
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.WatchlistItems.CountAsync());

        db.Watchlists.Add(Watchlist.CreateDefault(owner));
        await AssertUniqueViolation(db, "IX_Watchlists_UserId");
        db.WatchlistItems.Add(new WatchlistItem { WatchlistId = original.Id, CmcCoinId = 1 });
        await AssertUniqueViolation(db, "IX_WatchlistItems_WatchlistId_CmcCoinId");

        // ExecuteDelete bypasses EF's in-memory cascades.
        await db.Users.Where(u => u.Id == owner).ExecuteDeleteAsync();
        Assert.False(await db.Watchlists.AnyAsync());
        Assert.False(await db.WatchlistItems.AnyAsync());
    }

    private static async Task AssertUniqueViolation(AppDbContext db, string index)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal(index, postgres.ConstraintName);
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task UpgradeBackfillsEachExistingAccountOnceAndPreservesListIdsOnRepeat()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.GetService<IMigrator>().MigrateAsync("20261220120544_AddLearningProgress");
        var a = new AppUser { UserName = "a" };
        var b = new AppUser { UserName = "b" };
        db.Users.AddRange(a, b);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await db.Database.MigrateAsync();
        var lists = await db.Watchlists.AsNoTracking().OrderBy(w => w.Id).ToArrayAsync();
        Assert.Equal(new[] { a.Id, b.Id }.Order(), lists.Select(w => w.UserId).Order());
        Assert.All(lists, list =>
        {
            Assert.True(list.IsDefault);
            Assert.Equal("My Watchlist", list.Name);
        });
        await db.Database.MigrateAsync();
        Assert.Equal(lists.Select(w => w.Id), await db.Watchlists.Select(w => w.Id).Order().ToArrayAsync());
    }
}
