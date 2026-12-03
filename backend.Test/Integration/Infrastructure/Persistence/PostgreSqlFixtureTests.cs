using backend.Features.Learning.Entities;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Infrastructure.Persistence;

public class PostgreSqlFixtureTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _database;

    public PostgreSqlFixtureTests(PostgreSqlFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task CreateFactoryAsync_DoesNotShareDataBetweenDatabases()
    {
        await using var firstFactory = await _database.CreateFactoryAsync();
        await using var secondFactory = await _database.CreateFactoryAsync();
        using (var scope = firstFactory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Lessons.ExecuteDeleteAsync();
            context.Lessons.Add(new Lesson
            {
                Slug = "only-in-first", Title = "First database", Content = "Test content", SortOrder = 1
            });
            await context.SaveChangesAsync();
        }
        using (var scope = secondFactory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Lessons.ExecuteDeleteAsync();
        }

        using (var scope = firstFactory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var lesson = Assert.Single(await context.Lessons.AsNoTracking().ToListAsync());
            Assert.Equal("only-in-first", lesson.Slug);
        }
        using (var scope = secondFactory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Empty(await context.Lessons.AsNoTracking().ToListAsync());
        }
    }
}
