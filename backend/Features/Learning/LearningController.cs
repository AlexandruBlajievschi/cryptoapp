using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using backend.Controllers;
using backend.Features.Learning.SubmitQuiz;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Learning;

public class LearningController : BaseApiController
{
    private readonly LearningService _learningService;

    public LearningController(LearningService learningService)
    {
        _learningService = learningService;
    }

    [HttpGet("glossary")]
    public async Task<IActionResult> GetGlossary(CancellationToken cancellationToken)
    {
        var terms = await _learningService.GetGlossaryTermsAsync(cancellationToken);

        return Ok(new { data = terms });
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

    [HttpGet("quizzes/{slug}")]
    public async Task<IActionResult> GetQuizBySlug([FromRoute] string slug, CancellationToken cancellationToken)
    {
        var quiz = await _learningService.GetQuizBySlugAsync(cancellationToken, slug);
        if (quiz is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Quiz not found.");
        }

        return Ok(new { data = quiz });
    }

    [HttpPost("quizzes/{quizId:int}/submissions")]
    public async Task<IActionResult> SubmitQuiz([FromRoute] int quizId, [FromBody] SubmitQuizRequest request,
        [FromServices] ProgressService progress, [FromServices] IAntiforgery antiforgery,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated == true)
        {
            if (userId is null) return Unauthorized();
            if (!await antiforgery.IsRequestValidAsync(HttpContext))
                return Problem(statusCode: 400, title: "Invalid antiforgery token.");
        }

        var quiz = await _learningService.GetQuizForSubmissionAsync(cancellationToken, quizId);
        if (quiz is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Quiz not found.");
        }

        var validator = new SubmitQuizRequestValidator(quiz);
        var validationResult = await validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary())
            {
                Title = "Please check your quiz answers."
            });
        }

        var result = QuizGrader.Grade(quiz, request);
        if (User.Identity?.IsAuthenticated == true && userId is not null)
            await progress.CompleteQuizAsync(userId, quizId, cancellationToken);

        return Ok(new { data = result });
    }
}
