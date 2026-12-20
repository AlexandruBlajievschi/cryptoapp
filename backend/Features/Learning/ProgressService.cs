using backend.Features.Learning.Contracts;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Learning;

public class ProgressService(AppDbContext db)
{
    public async Task<ProgressDto> GetAsync(string userId, CancellationToken ct)
    {
        var lessons = await db.LessonProgress.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => p.LessonId).Order().ToArrayAsync(ct);
        var quizzes = await db.QuizProgress.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => p.QuizId).Order().ToArrayAsync(ct);
        return new ProgressDto(lessons, quizzes);
    }

    public async Task<bool> CompleteLessonAsync(string userId, int lessonId, CancellationToken ct)
    {
        if (!await db.Lessons.AnyAsync(l => l.Id == lessonId, ct)) return false;

        // A retry or concurrent request keeps the original completion time.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "LessonProgress" ("UserId", "LessonId", "CompletedAtUtc")
            VALUES ({userId}, {lessonId}, CURRENT_TIMESTAMP)
            ON CONFLICT ("UserId", "LessonId") DO NOTHING
            """, ct);
        return true;
    }

    public async Task CompleteQuizAsync(string userId, int quizId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "QuizProgress" ("UserId", "QuizId", "CompletedAtUtc")
            VALUES ({userId}, {quizId}, CURRENT_TIMESTAMP)
            ON CONFLICT ("UserId", "QuizId") DO NOTHING
            """, ct);
    }
}
