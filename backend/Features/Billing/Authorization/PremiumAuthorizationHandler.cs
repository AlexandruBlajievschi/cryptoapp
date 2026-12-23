using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace backend.Features.Billing.Authorization;

public sealed class PremiumRequirement : IAuthorizationRequirement
{
    public const string Policy = "Premium";
}

public sealed class PremiumAuthorizationHandler(BillingService billing)
    : AuthorizationHandler<PremiumRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        PremiumRequirement requirement)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (context.User.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(userId)) return;

        var ct = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        if ((await billing.GetEntitlementsAsync(userId, ct)).IsPremium)
            context.Succeed(requirement);
    }
}
