using System.Security.Claims;
using backend.Controllers;
using backend.Features.Billing.Contracts;
using backend.Infrastructure.ExternalApis.Stripe;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Billing;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class BillingController(BillingService billing) : BaseApiController
{
    [HttpPost("checkout")]
    public async Task<IActionResult> Checkout(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        if (Request.QueryString.HasValue || Request.ContentLength > 0 ||
            HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return Problem(statusCode: 400, title: "Checkout accepts no body or query parameters.");

        try
        {
            var url = await billing.StartCheckoutAsync(userId, ct);
            if (url is null)
                return Problem(statusCode: 409, title: "Checkout has already been completed.");
            return Ok(new { data = new CheckoutDto(url) });
        }
        catch (CheckoutProviderException ex)
        {
            return Problem(statusCode: ex.Temporary ? 503 : 502,
                title: "Could not open Checkout. Please try again later.");
        }
    }
}
