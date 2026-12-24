using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using backend.Controllers;
using backend.Features.Markets.Exceptions;
using backend.Features.Watchlists.AddCoin;
using backend.Features.Billing.Authorization;
using backend.Features.Watchlists.CreateWatchlist;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Watchlists;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class WatchlistsController(WatchlistService service) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        return Ok(new { data = await service.GetAsync(userId, ct) });
    }

    [HttpPost]
    [Authorize(Policy = PremiumRequirement.Policy)]
    public async Task<IActionResult> Create([FromBody] CreateWatchlistRequest request,
        [FromServices] CreateWatchlistRequestValidator validator, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        var data = await service.CreateAsync(userId, request.Name, ct);
        if (data is null) return Problem(statusCode: 409, title: "Maximum watchlist count reached.");
        return StatusCode(StatusCodes.Status201Created, new { data });
    }

    [HttpPost("{id}/coins")]
    public async Task<IActionResult> Add([FromRoute, Range(1, int.MaxValue)] int id,
        [FromBody] AddCoinRequest request, [FromServices] AddCoinRequestValidator validator, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));

        AddCoinResult result;
        try
        {
            result = await service.AddCoinAsync(userId, id, request.CmcCoinId, ct);
        }
        catch (MarketDataProviderException error) when (error is not
            (MarketDataProviderTimeoutException or MarketDataProviderRateLimitException))
        {
            // The global handler preserves provider Retry-After headers and maps timeouts to 504.
            return Problem(statusCode: 503, title: "Coin verification is temporarily unavailable.");
        }

        return result switch
        {
            AddCoinResult.Added => Created($"/api/watchlists/{id}/coins/{request.CmcCoinId}",
                new { data = new { request.CmcCoinId } }),
            AddCoinResult.WatchlistMissing => Problem(statusCode: 404, title: "Watchlist not found."),
            AddCoinResult.CoinMissing => Problem(statusCode: 404, title: "Coin not found."),
            AddCoinResult.Duplicate => Problem(statusCode: 409, title: "Coin already saved."),
            AddCoinResult.Busy => Problem(statusCode: 503, title: "Watchlist is busy. Please try again."),
            AddCoinResult.Full => Problem(statusCode: 409, title: "Watchlist limit reached.",
                detail: "Remove a coin before adding another to this watchlist."),
            _ => throw new InvalidOperationException("Unexpected watchlist result.")
        };
    }

    [HttpDelete("{id}/coins/{coinId}")]
    public async Task<IActionResult> Remove([FromRoute, Range(1, int.MaxValue)] int id,
        [FromRoute, Range(1, int.MaxValue)] int coinId, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        if (!await service.RemoveCoinAsync(userId, id, coinId, ct))
            return Problem(statusCode: 404, title: "Watchlist item not found.");

        return NoContent();
    }
}
