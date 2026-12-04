using backend.Infrastructure.Persistence;
using backend.Features.Learning.Seeding;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
    public async Task Migrate_SeedsQuizAndRestoresContentWithoutReplacingIds()
    {
        await using var factory = await _database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var quiz = await context.Quizzes.Include(quiz => quiz.Questions)
            .ThenInclude(question => question.Options).SingleAsync();
        var quizId = quiz.Id;
        var questionIds = quiz.Questions.OrderBy(question => question.SortOrder).Select(question => question.Id).ToArray();
        var optionIds = quiz.Questions.SelectMany(question => question.Options).Select(option => option.Id).Order().ToArray();
        Assert.Equal(5, questionIds.Length);
        Assert.Equal(15, optionIds.Length);

        quiz.Title = "Edited locally";
        var firstQuestion = quiz.Questions.Single(question => question.SortOrder == 1);
        firstQuestion.Explanation = "Edited locally";
        firstQuestion.Options.Single(option => option.SortOrder == 1).IsCorrect = false;
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        // Exercise both EF seeding hooks, including repeated runs with no pending migrations.
        context.Database.Migrate();
        await context.Database.MigrateAsync();
        context.ChangeTracker.Clear();

        var seededQuiz = await context.Quizzes.Include(quiz => quiz.Questions)
            .ThenInclude(question => question.Options).SingleAsync();
        var expected = Assert.Single(LearningSeedCatalog.Load().Quizzes);
        Assert.Equal(quizId, seededQuiz.Id);
        Assert.Equal(expected.Title, seededQuiz.Title);
        Assert.Equal(questionIds, seededQuiz.Questions.OrderBy(question => question.SortOrder).Select(question => question.Id));
        Assert.Equal(optionIds, seededQuiz.Questions.SelectMany(question => question.Options).Select(option => option.Id).Order());
        foreach (var question in seededQuiz.Questions)
        {
            var expectedQuestion = expected.Questions.Single(seed => seed.SortOrder == question.SortOrder);
            Assert.Equal(expectedQuestion.Explanation, question.Explanation);
            Assert.Equal(expectedQuestion.Options.Single(option => option.IsCorrect).SortOrder,
                Assert.Single(question.Options, option => option.IsCorrect).SortOrder);
        }
    }

    [Fact]
    public async Task MigrateAsync_DowngradeSkipsQuizSeedingAndCanUpgradeAgain()
    {
        await using var factory = await _database.CreateFactoryAsync();
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await context.GetService<IMigrator>().MigrateAsync("20261124181412_InitialLearningSchema");
        Assert.Single(await context.Database.GetAppliedMigrationsAsync());
        Assert.Equal(6, await context.Lessons.CountAsync());

        await context.Database.MigrateAsync();
        Assert.Equal(1, await context.Quizzes.CountAsync());
        Assert.Equal(5, await context.QuizQuestions.CountAsync());
        Assert.Equal(15, await context.QuizAnswerOptions.CountAsync());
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
