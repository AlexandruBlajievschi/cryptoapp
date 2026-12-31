using System.Security.Claims;
using System.Text;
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
public class BillingController(BillingService billing, ILogger<BillingController> logger) : BaseApiController
{
    [HttpGet("entitlements")]
    public async Task<IActionResult> Entitlements(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        return Ok(new { data = await billing.GetEntitlementsAsync(userId, ct) });
    }

    [HttpPost("webhook")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        try
        {
            using var reader = new StreamReader(Request.Body, new UTF8Encoding(false, true),
                detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            var body = await reader.ReadToEndAsync(ct);
            await billing.ProcessWebhookAsync(body, Request.Headers["Stripe-Signature"].ToString(), ct);
            return Ok();
        }
        catch (Exception ex) when (ex is InvalidWebhookException or DecoderFallbackException)
        {
            if (ex is DecoderFallbackException) BillingLog.Webhook(logger, "Rejected");
            return Problem(statusCode: 400, title: "Invalid Stripe webhook.");
        }
        catch (SubscriptionUnavailableException)
        {
            return Problem(statusCode: 503, title: "Could not synchronize Stripe subscription.");
        }
    }

    private bool HasBodyOrQuery() =>
        Request.QueryString.HasValue || Request.ContentLength > 0 ||
        HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true;

    [HttpPost("portal-session")]
    public async Task<IActionResult> PortalSession(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        if (HasBodyOrQuery())
            return Problem(statusCode: 400, title: "Portal accepts no body or query parameters.");

        try
        {
            var url = await billing.StartPortalAsync(userId, ct);
            if (url is null)
                return Problem(statusCode: 409, title: "No eligible billing account is available.");
            return Ok(new { data = new PortalSessionDto(url) });
        }
        catch (PortalProviderException ex)
        {
            return Problem(statusCode: ex.Temporary ? 503 : 502,
                title: "Could not open subscription management. Please try again later.");
        }
    }

    [HttpPost("checkout")]
    public async Task<IActionResult> Checkout(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        if (HasBodyOrQuery())
            return Problem(statusCode: 400, title: "Checkout accepts no body or query parameters.");

        try
        {
            var url = await billing.StartCheckoutAsync(userId, ct);
            if (url is null)
                return Problem(statusCode: 409, title: "An existing subscription or pending payment prevents another Checkout.");
            return Ok(new { data = new CheckoutDto(url) });
        }
        catch (CheckoutProviderException ex)
        {
            return Problem(statusCode: ex.Temporary ? 503 : 502,
                title: "Could not open Checkout. Please try again later.");
        }
    }
}
