using backend.Features.Learning.Seeding;
using Microsoft.EntityFrameworkCore;

namespace backend.Infrastructure.Persistence;

public static class LearningSeeder
{
    private const string RequiredSchema = "20261124181412_InitialLearningSchema";
    private const string QuizSchema = "20261204114745_AddLearningQuizzes";

    public static void Seed(DbContext context)
    {
        // EF also invokes seeding after downgrades, including a rollback to an empty database.
        var appliedMigrations = context.Database.GetAppliedMigrations().ToArray();
        if (!appliedMigrations.Contains(RequiredSchema))
        {
            return;
        }

        var catalog = LearningSeedCatalog.Load();
        LessonSeeder.Seed(context, catalog.Lessons);
        GlossarySeeder.Seed(context, catalog.GlossaryTerms);
        if (appliedMigrations.Contains(QuizSchema))
        {
            QuizSeeder.Seed(context, catalog.Quizzes);
        }
        context.SaveChanges();
    }

    public static async Task SeedAsync(DbContext context, CancellationToken cancellationToken)
    {
        var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        if (!appliedMigrations.Contains(RequiredSchema))
        {
            return;
        }

        var catalog = LearningSeedCatalog.Load();
        await LessonSeeder.SeedAsync(context, catalog.Lessons, cancellationToken);
        await GlossarySeeder.SeedAsync(context, catalog.GlossaryTerms, cancellationToken);
        if (appliedMigrations.Contains(QuizSchema))
        {
            await QuizSeeder.SeedAsync(context, catalog.Quizzes, cancellationToken);
        }
        await context.SaveChangesAsync(cancellationToken);
    }
}
