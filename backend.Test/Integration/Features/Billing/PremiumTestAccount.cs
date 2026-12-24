using backend.Features.Billing.Entities;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Billing;

internal static class PremiumTestAccount
{
    public static async Task SetAsync(IServiceProvider services, bool active = true)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.BillingSubscriptions.SingleOrDefaultAsync();
        if (row is null)
        {
            row = new BillingSubscription
            {
                UserId = await db.Users.Select(u => u.Id).SingleAsync(),
                StripeSubscriptionId = "sub_test", StripeCustomerId = "cus_test", StripePriceId = "price_fake",
                Status = "active", CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow,
                CurrentPeriodEndUtc = DateTimeOffset.UtcNow.AddDays(10)
            };
            db.BillingSubscriptions.Add(row);
        }
        row.Status = active ? "active" : "canceled";
        await db.SaveChangesAsync();
    }
}
