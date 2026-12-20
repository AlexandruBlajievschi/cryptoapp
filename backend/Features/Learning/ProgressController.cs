using System.Security.Claims;
using backend.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Learning;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ProgressController(ProgressService progress) : BaseApiController
{
    [HttpGet("/api/me/progress")]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        return Ok(new { data = await progress.GetAsync(userId, ct) });
    }

    [HttpPut("/api/me/progress/lessons/{lessonId:int}")]
    public async Task<IActionResult> CompleteLesson([FromRoute] int lessonId, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        if (!await progress.CompleteLessonAsync(userId, lessonId, ct))
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Lesson not found.");

        return NoContent();
    }
}
