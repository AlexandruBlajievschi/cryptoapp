using backend.Controllers;
using backend.Features.Auth.Login;
using backend.Features.Auth.Register;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Auth;

[AutoValidateAntiforgeryToken]
public class AuthController : BaseApiController
{
    private readonly AuthService _authService;

    public AuthController(AuthService authService)
    {
        _authService = authService;
    }

    [HttpGet("antiforgery")]
    public IActionResult GetAntiforgeryToken([FromServices] IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { data = new { tokens.HeaderName, tokens.RequestToken } });
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request,
        [FromServices] RegisterRequestValidator validator, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        var result = await _authService.RegisterAsync(request);
        if (result.Succeeded)
        {
            return StatusCode(StatusCodes.Status201Created);
        }

        foreach (var error in result.Errors)
        {
            if (error.Code.StartsWith("Password", StringComparison.Ordinal))
            {
                ModelState.AddModelError(nameof(request.Password), error.Description);
            }
            else if (!ModelState.ContainsKey(nameof(request.Email)))
            {
                ModelState.AddModelError(nameof(request.Email), "Unable to register with this email address.");
            }
        }

        return ValidationProblem(ModelState);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        if (!await _authService.LoginAsync(request))
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.");
        }

        return NoContent();
    }

    [Authorize]
    [HttpGet("/api/me")]
    public async Task<IActionResult> GetCurrentUser()
    {
        var user = await _authService.GetCurrentUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(new { data = user });
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await _authService.LogoutAsync();
        return NoContent();
    }
}
