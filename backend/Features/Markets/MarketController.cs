using System.Globalization;
using backend.Controllers;
using backend.Infrastructure.Caching;
using backend.Features.Markets.GetCoins;
using backend.Features.Markets.GetCoinById;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Markets;

public class MarketController : BaseApiController
{
    private readonly TimeProvider _clock;
    private readonly MarketService _marketService;
    private readonly SentimentService _sentimentService;
    private readonly GetMarketCoinsRequestValidator _validationRules;
    private readonly GetMarketCoinRequestValidator _coinValidationRules;

    public MarketController(MarketService marketService, GetMarketCoinsRequestValidator validationRules,
        GetMarketCoinRequestValidator coinValidationRules, SentimentService sentimentService, TimeProvider clock)
    {
        _clock = clock;
        _marketService = marketService;
        _sentimentService = sentimentService;
        _validationRules = validationRules;
        _coinValidationRules = coinValidationRules;
    }

    [HttpGet("sentiment")]
    public async Task<IActionResult> GetSentiment(CancellationToken cancellationToken)
    {
        var sentiment = await _sentimentService.GetCurrentAsync(cancellationToken);
        return MarketResponse(sentiment);
    }

    [HttpGet("coins")]
    public async Task<IActionResult> GetCoins(CancellationToken cancellationToken,
        [FromQuery] GetMarketCoinsRequest getMarketCoinsRequest, [FromQuery] bool allowStale = false)
    {
        int page = getMarketCoinsRequest.Page;
        int limit = getMarketCoinsRequest.Limit;
        var validationResult = await _validationRules.ValidateAsync(getMarketCoinsRequest , cancellationToken);

        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }
        var coins = await _marketService.GetCoinsAsync(cancellationToken, page, limit, allowStale);

        return MarketResponse(coins);
    }

    [HttpGet("coins/{id:int}")]
    public async Task<IActionResult> GetCoinById(
        [FromRoute] GetMarketCoinRequest request, CancellationToken cancellationToken, [FromQuery] bool allowStale = false)
    {
        var validationResult = await _coinValidationRules.ValidateAsync(request, cancellationToken);

        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var coin = await _marketService.GetCoinForDisplayAsync(cancellationToken, request.Id, allowStale);

        if (coin is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Coin not found.");
        }

        return MarketResponse(coin);
    }

    private IActionResult MarketResponse<T>(CacheResult<T> result)
    {
        if (result.ExpiresAt is DateTimeOffset expiresAt)
        {
            var seconds = Math.Max(0, Math.Ceiling((expiresAt - _clock.GetUtcNow()).TotalSeconds));
            Response.Headers["X-Cache"] = result.Status.ToString().ToUpperInvariant();
            Response.Headers["X-Cache-Expires-In"] = seconds.ToString(CultureInfo.InvariantCulture);
        }

        return Ok(new { data = result.Value });
    }
}
