using System.Security.Claims;
using backend.Controllers;
using backend.Features.Markets.Exceptions;
using backend.Features.Portfolio.GetTransactions;
using backend.Features.Portfolio.CreateTransaction;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Portfolio;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class PortfolioController(PortfolioService service) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        return Ok(new { data = await service.GetAsync(userId, ct) });
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> History([FromQuery] GetTransactionsRequest request,
        [FromServices] GetTransactionsRequestValidator validator, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        var data = await service.GetHistoryAsync(userId, request.Page, request.Limit, ct);
        return Ok(new { data });
    }

    [HttpPost("transactions")]
    public async Task<IActionResult> Create([FromBody] CreateTransactionRequest request,
        [FromServices] CreateTransactionRequestValidator validator, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        try
        {
            var (trade, failure) = await service.CreateAsync(userId, request, ct);
            return failure switch
            {
                null => StatusCode(StatusCodes.Status201Created, new { data = trade }),
                TradeFailure.UnknownCoin => Problem(statusCode: 404, title: "Coin not found."),
                TradeFailure.InsufficientHoldings => Problem(statusCode: 409, title: "Insufficient holdings."),
                TradeFailure.UnavailablePrice => PriceUnavailable(),
                _ => throw new InvalidOperationException("Unexpected trade result.")
            };
        }
        catch (MarketDataProviderException error) when (error is not
            (MarketDataProviderTimeoutException or MarketDataProviderRateLimitException))
        {
            return PriceUnavailable();
        }
    }

    private ObjectResult PriceUnavailable() =>
        Problem(statusCode: 503, title: "A reference price is temporarily unavailable.");
}
