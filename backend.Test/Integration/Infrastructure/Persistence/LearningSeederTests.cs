using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Infrastructure.Persistence;

public class LearningSeederTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _database;

    public LearningSeederTests(PostgreSqlFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task MigrateAsync_SeedsCurriculumAndPreservesIdsOnRepeat()
    {
        await using var factory = await _database.CreateFactoryAsync();
        int[] lessonIds;
        int[] termIds;
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Empty(await context.Database.GetPendingMigrationsAsync());
            lessonIds = await context.Lessons.OrderBy(lesson => lesson.Id)
                .Select(lesson => lesson.Id).ToArrayAsync();
            termIds = await context.GlossaryTerms.OrderBy(term => term.Id)
                .Select(term => term.Id).ToArrayAsync();
            Assert.Equal(6, lessonIds.Length);
            Assert.Equal(25, termIds.Length);

            await context.Database.MigrateAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(lessonIds, await context.Lessons.OrderBy(lesson => lesson.Id)
                .Select(lesson => lesson.Id).ToArrayAsync());
            Assert.Equal(termIds, await context.GlossaryTerms.OrderBy(term => term.Id)
                .Select(term => term.Id).ToArrayAsync());
            Assert.Equal(new[] { "what-is-crypto", "blockchain", "bitcoin-vs-altcoins",
                    "wallets-and-private-keys", "exchanges", "risks-and-scams" },
                await context.Lessons.OrderBy(lesson => lesson.SortOrder).ThenBy(lesson => lesson.Id)
                    .Select(lesson => lesson.Slug).ToArrayAsync());
        }
    }
}
