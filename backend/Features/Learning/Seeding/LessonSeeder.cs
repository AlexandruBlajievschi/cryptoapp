using backend.Features.Learning.Entities;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Learning.Seeding;

internal static class LessonSeeder
{
    public static void Seed(DbContext context, IReadOnlyList<Lesson> seeds)
    {
        Apply(context, seeds, context.Set<Lesson>().ToList());
    }

    public static async Task SeedAsync(DbContext context, IReadOnlyList<Lesson> seeds, CancellationToken cancellationToken)
    {
        Apply(context, seeds, await context.Set<Lesson>().ToListAsync(cancellationToken));
    }

    private static void Apply(DbContext context, IReadOnlyList<Lesson> seeds, List<Lesson> existingLessons)
    {
        var lessonsBySlug = existingLessons.ToDictionary(lesson => lesson.Slug);
        foreach (var seed in seeds)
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
    }
}
