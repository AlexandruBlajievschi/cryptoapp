using backend.Features.Learning.Contracts;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Learning;

public class LearningService
{
    private readonly AppDbContext _dbContext;

    public LearningService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<LessonSummaryDto>> GetLessonsAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.Lessons
            .AsNoTracking()
            .OrderBy(lesson => lesson.SortOrder)
            .ThenBy(lesson => lesson.Id)
            .Select(lesson => new LessonSummaryDto
            {
                Id = lesson.Id,
                Slug = lesson.Slug,
                Title = lesson.Title,
                SortOrder = lesson.SortOrder
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<LessonDto?> GetLessonBySlugAsync(CancellationToken cancellationToken, string slug)
    {
        return await _dbContext.Lessons
            .AsNoTracking()
            .Where(lesson => lesson.Slug == slug)
            .Select(lesson => new LessonDto
            {
                Id = lesson.Id,
                Slug = lesson.Slug,
                Title = lesson.Title,
                SortOrder = lesson.SortOrder,
                Content = lesson.Content
            })
            .SingleOrDefaultAsync(cancellationToken);
    }
}
