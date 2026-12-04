using backend.Features.Learning.Entities;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Learning.Seeding;

internal static class QuizSeeder
{
    public static void Seed(DbContext context, IReadOnlyList<Quiz> seeds)
    {
        Apply(context, seeds, context.Set<Quiz>().AsSingleQuery()
            .Include(quiz => quiz.Questions).ThenInclude(question => question.Options).ToList());
    }

    public static async Task SeedAsync(DbContext context, IReadOnlyList<Quiz> seeds, CancellationToken cancellationToken)
    {
        Apply(context, seeds, await context.Set<Quiz>().AsSingleQuery()
            .Include(quiz => quiz.Questions).ThenInclude(question => question.Options).ToListAsync(cancellationToken));
    }

    private static void Apply(DbContext context, IReadOnlyList<Quiz> seeds, List<Quiz> existingQuizzes)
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
}
