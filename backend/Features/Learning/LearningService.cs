using backend.Features.Learning.Contracts;
using backend.Features.Learning.Entities;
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

    public async Task<IReadOnlyList<GlossaryTermDto>> GetGlossaryTermsAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.GlossaryTerms
            .AsNoTracking()
            .OrderBy(term => term.Term)
            .Select(term => new GlossaryTermDto
            {
                Id = term.Id,
                Term = term.Term,
                Definition = term.Definition
            })
            .ToListAsync(cancellationToken);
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

    public async Task<QuizDto?> GetQuizBySlugAsync(CancellationToken cancellationToken, string slug)
    {
        return await _dbContext.Quizzes.AsNoTracking().AsSingleQuery()
            .Where(quiz => quiz.Slug == slug)
            .Select(quiz => new QuizDto
            {
                Id = quiz.Id,
                Slug = quiz.Slug,
                Title = quiz.Title,
                Questions = quiz.Questions.OrderBy(question => question.SortOrder).ThenBy(question => question.Id)
                    .Select(question => new QuizQuestionDto
                    {
                        Id = question.Id,
                        Text = question.Text,
                        SortOrder = question.SortOrder,
                        Options = question.Options.OrderBy(option => option.SortOrder).ThenBy(option => option.Id)
                            .Select(option => new QuizAnswerOptionDto
                            {
                                Id = option.Id,
                                Text = option.Text,
                                SortOrder = option.SortOrder
                            }).ToList()
                    }).ToList()
            }).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<Quiz?> GetQuizForSubmissionAsync(CancellationToken cancellationToken, int quizId)
    {
        return await _dbContext.Quizzes.AsNoTracking().AsSingleQuery()
            .Include(quiz => quiz.Questions).ThenInclude(question => question.Options)
            .SingleOrDefaultAsync(quiz => quiz.Id == quizId, cancellationToken);
    }
}
