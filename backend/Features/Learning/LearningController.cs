using backend.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Learning;

public class LearningController : BaseApiController
{
    private readonly LearningService _learningService;

    public LearningController(LearningService learningService)
    {
        _learningService = learningService;
    }

    [HttpGet("lessons")]
    public async Task<IActionResult> GetLessons(CancellationToken cancellationToken)
    {
        var lessons = await _learningService.GetLessonsAsync(cancellationToken);

        return Ok(new { data = lessons });
    }

    [HttpGet("lessons/{slug}")]
    public async Task<IActionResult> GetLessonBySlug([FromRoute] string slug, CancellationToken cancellationToken)
    {
        var lesson = await _learningService.GetLessonBySlugAsync(cancellationToken, slug);

        if (lesson is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Lesson not found.");
        }

        return Ok(new { data = lesson });
    }
}
