using backend.Features.Learning.Entities;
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
        Apply(context, catalog,
            context.Set<Lesson>().ToList(), context.Set<GlossaryTerm>().ToList());
        if (appliedMigrations.Contains(QuizSchema))
        {
            ApplyQuizzes(context, catalog.Quizzes,
                context.Set<Quiz>().AsSingleQuery().Include(quiz => quiz.Questions).ThenInclude(question => question.Options).ToList());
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
        Apply(context, catalog,
            await context.Set<Lesson>().ToListAsync(cancellationToken),
            await context.Set<GlossaryTerm>().ToListAsync(cancellationToken));
        if (appliedMigrations.Contains(QuizSchema))
        {
            ApplyQuizzes(context, catalog.Quizzes,
                await context.Set<Quiz>().AsSingleQuery().Include(quiz => quiz.Questions).ThenInclude(question => question.Options)
                    .ToListAsync(cancellationToken));
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    private static void ApplyQuizzes(DbContext context, IReadOnlyList<Quiz> seeds, List<Quiz> existingQuizzes)
    {
        var quizzesBySlug = existingQuizzes.ToDictionary(quiz => quiz.Slug);
        foreach (var seed in seeds)
        {
            if (!quizzesBySlug.TryGetValue(seed.Slug, out var quiz))
            {
                context.Set<Quiz>().Add(seed);
                continue;
            }

            quiz.Title = seed.Title;
            // SortOrder identifies seed questions/options; preserve it when editing their content.
            var questionsByOrder = quiz.Questions.ToDictionary(question => question.SortOrder);
            foreach (var seedQuestion in seed.Questions)
            {
                if (!questionsByOrder.TryGetValue(seedQuestion.SortOrder, out var question))
                {
                    quiz.Questions.Add(seedQuestion);
                    continue;
                }

                question.Text = seedQuestion.Text;
                question.Explanation = seedQuestion.Explanation;
                var optionsByOrder = question.Options.ToDictionary(option => option.SortOrder);
                foreach (var seedOption in seedQuestion.Options)
                {
                    if (!optionsByOrder.TryGetValue(seedOption.SortOrder, out var option))
                    {
                        question.Options.Add(seedOption);
                        continue;
                    }

                    option.Text = seedOption.Text;
                    option.IsCorrect = seedOption.IsCorrect;
                }
            }
        }
    }

    private static void Apply(DbContext context, LearningSeedCatalog catalog,
        List<Lesson> existingLessons, List<GlossaryTerm> existingTerms)
    {
        var lessonsBySlug = existingLessons.ToDictionary(lesson => lesson.Slug);
        foreach (var seed in catalog.Lessons)
        {
            if (!lessonsBySlug.TryGetValue(seed.Slug, out var lesson))
            {
                context.Set<Lesson>().Add(seed);
                continue;
            }

            lesson.Title = seed.Title;
            lesson.Content = seed.Content;
            lesson.SortOrder = seed.SortOrder;
        }

        var termsByName = existingTerms.ToDictionary(term => term.Term);
        foreach (var seed in catalog.GlossaryTerms)
        {
            if (!termsByName.TryGetValue(seed.Term, out var term))
            {
                context.Set<GlossaryTerm>().Add(seed);
                continue;
            }

            term.Definition = seed.Definition;
        }
    }
}
