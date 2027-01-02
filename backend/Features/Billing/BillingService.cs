using backend.Features.Billing.Contracts;
using backend.Features.Billing.Entities;
using backend.Infrastructure.ExternalApis.Stripe;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Features.Billing;

public class BillingService(IStripeCheckoutClient stripe, StripePortalClient portal, AppDbContext db,
    StripeWebhookVerifier verifier, StripeSubscriptionClient subscriptions, IOptions<StripeOptions> options,
    TimeProvider clock, ILogger<BillingService> logger)
{
    private IQueryable<BillingSubscription> ActiveSubscriptions(string userId)
    {
        var now = clock.GetUtcNow();
        var priceId = options.Value.PriceId;
        return db.BillingSubscriptions.AsNoTracking()
            .Where(s => s.UserId == userId && s.StripePriceId == priceId &&
                        s.Status == "active" && s.CurrentPeriodEndUtc > now);
    }

    public Task<bool> HasPremiumAsync(string userId, CancellationToken ct) =>
        ActiveSubscriptions(userId).AnyAsync(ct);

    public async Task<EntitlementsDto> GetEntitlementsAsync(string userId, CancellationToken ct)
    {
        var plan = await ActiveSubscriptions(userId)
            .OrderByDescending(s => s.CurrentPeriodEndUtc)
            .ThenBy(s => s.CancelAtPeriodEnd)
            .Select(s => new { s.CurrentPeriodEndUtc, s.CancelAtPeriodEnd })
            .FirstOrDefaultAsync(ct);
        var customer = await PortalCustomerAsync(userId, ct);
        return new(plan?.CurrentPeriodEndUtc, plan?.CancelAtPeriodEnd ?? false, customer != null);
    }

    private async Task<string?> PortalCustomerAsync(string userId, CancellationToken ct)
    {
        // A portal exposes the whole customer, including historical subscriptions.
        var now = clock.GetUtcNow();
        var candidates = await db.BillingSubscriptions.AsNoTracking()
            .Where(s => s.UserId == userId && s.StripePriceId == options.Value.PriceId &&
                        ((s.Status == "active" && s.CurrentPeriodEndUtc > now) ||
                         s.Status == "past_due" || s.Status == "unpaid"))
            .Select(s => s.StripeCustomerId)
            .Distinct()
            .Take(2)
            .Select(id => new
            {
                Id = id,
                Shared = db.BillingSubscriptions.Any(other => other.StripeCustomerId == id && other.UserId != userId)
            })
            .ToListAsync(ct);
        if (candidates.Count != 1 || candidates[0].Shared || string.IsNullOrWhiteSpace(candidates[0].Id))
            return null;
        return candidates[0].Id;
    }

    public async Task<string?> StartPortalAsync(string userId, CancellationToken ct)
    {
        var customer = await PortalCustomerAsync(userId, ct);
        return customer is null ? null : await portal.CreateAsync(customer, ct);
    }

    private static readonly TimeSpan CheckoutRetryWindow = TimeSpan.FromHours(23);

    // A null URL means another subscription or an unconfirmed Checkout blocks purchase.
    public async Task<string?> StartCheckoutAsync(string userId, CancellationToken ct)
    {
        // Re-read under the same per-account lock after committing a new retry key.
        // Another API instance can finish the request between the two transactions.
        var posted = false;
        while (true)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({userId}, 1))", ct);
            var subscriptionsForUser = db.BillingSubscriptions.Where(s => s.UserId == userId);
            if (await subscriptionsForUser.AnyAsync(s =>
                s.Status != "canceled" && s.Status != "incomplete_expired", ct))
                return null;

            var attempt = await db.CheckoutAttempts.SingleOrDefaultAsync(a => a.UserId == userId, ct);
            var now = clock.GetUtcNow();
            if (attempt != null && attempt.SessionId is null)
            {
                var retryUntil = attempt.StartedAtUtc + CheckoutRetryWindow;
                if (now < retryUntil)
                {
                    if (posted) return null;
                    var created = await stripe.CreateAsync(userId, attempt.IdempotencyKey.ToString("N"), ct);
                    attempt.SessionId = created.Id;
                    posted = true;
                }
                else
                {
                    // A pruned key could create a second session. Resolve the original attempt first.
                    attempt.SessionId = await stripe.FindSessionIdAsync(userId, attempt.StartedAtUtc, retryUntil, ct);
                }

                if (attempt.SessionId != null)
                {
                    // A replayed POST can say "open" after completion. Keep the ID even if GET fails.
                    await db.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                    db.Entry(attempt).State = EntityState.Detached;
                    continue;
                }
            }

            if (attempt?.SessionId is { } id)
            {
                var current = await stripe.GetAsync(id, userId, ct);
                if (current.Status == "open") return current.Url;

                // A previous cancellation cannot release a newer Checkout awaiting its webhook.
                if (current.Status == "complete" && (current.SubscriptionId is null ||
                    !await subscriptionsForUser.AnyAsync(s => s.StripeSubscriptionId == current.SubscriptionId &&
                        (s.Status == "canceled" || s.Status == "incomplete_expired"), ct)))
                    return null;
            }
            if (posted) return null;

            // Reserve a fresh key before the Stripe POST so a lost response can be retried.
            if (attempt is null)
            {
                attempt = new CheckoutAttempt { UserId = userId };
                db.CheckoutAttempts.Add(attempt);
            }
            attempt.SessionId = null;
            attempt.IdempotencyKey = Guid.NewGuid();
            attempt.StartedAtUtc = now;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            db.Entry(attempt).State = EntityState.Detached;
        }
    }

    public async Task ProcessWebhookAsync(string body, string signature, CancellationToken ct)
    {
        SubscriptionEvent? notification = null;
        try
        {
            notification = verifier.Verify(body, signature);
            if (notification is null)
            {
                BillingLog.Webhook(logger, "Ignored");
                return;
            }

            var processed = await SynchronizeAsync(notification, ct);
            BillingLog.Webhook(logger, processed ? "Processed" : "Duplicate", notification.Type);
        }
        catch (Exception error)
        {
            var outcome = error switch
            {
                InvalidWebhookException when notification is null => "Rejected",
                InvalidWebhookException => "ValidationFailed",
                SubscriptionUnavailableException => "ProviderFailed",
                DbUpdateException or System.Data.Common.DbException => "PersistenceFailed",
                OperationCanceledException when ct.IsCancellationRequested => "Cancelled",
                _ => "UnexpectedFailure"
            };
            BillingLog.Webhook(logger, outcome, notification?.Type);
            throw;
        }
    }

    private async Task<bool> SynchronizeAsync(SubscriptionEvent notification, CancellationToken ct)
    {
        var id = notification.SubscriptionId;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize the lookup and write across API instances, including the first insert.
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({id}, 0))", ct);
        if (await db.ProcessedStripeEvents.AnyAsync(e => e.EventId == notification.Id, ct)) return false;

        var current = await subscriptions.GetAsync(id, ct);
        var existing = await db.BillingSubscriptions.SingleOrDefaultAsync(s => s.StripeSubscriptionId == id, ct);
        if (current.PriceId != options.Value.PriceId || current.ProductId != options.Value.ProductId ||
            string.IsNullOrWhiteSpace(current.UserId) ||
            (existing != null && (existing.UserId != current.UserId || existing.StripeCustomerId != current.CustomerId)) ||
            !await db.Users.AnyAsync(u => u.Id == current.UserId, ct))
        {
            throw new InvalidWebhookException();
        }

        var previousStatus = existing?.Status;
        var change = DescribeChange(existing, current);

        var now = clock.GetUtcNow();
        if (existing is null)
        {
            existing = new BillingSubscription
            {
                UserId = current.UserId,
                StripeSubscriptionId = id,
                StripeCustomerId = current.CustomerId,
                StripePriceId = current.PriceId,
                Status = current.Status,
                CreatedAtUtc = now
            };
            db.BillingSubscriptions.Add(existing);
        }
        existing.Status = current.Status;
        existing.StripePriceId = current.PriceId;
        existing.CancelAtPeriodEnd = current.CancelAtPeriodEnd;
        existing.CurrentPeriodEndUtc = current.PeriodEnd;
        existing.UpdatedAtUtc = now;
        db.ProcessedStripeEvents.Add(new ProcessedStripeEvent
        {
            EventId = notification.Id,
            EventType = notification.Type,
            ProcessedAtUtc = now
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        BillingLog.Sync(logger, previousStatus, current.Status, current.CancelAtPeriodEnd, change);
        return true;
    }

    private static string DescribeChange(BillingSubscription? existing, SubscriptionState current)
    {
        if (existing is null) return "Created";

        // A later event can refresh UpdatedAtUtc without changing billing state.
        var unchanged = existing.Status == current.Status && existing.StripePriceId == current.PriceId &&
            existing.CancelAtPeriodEnd == current.CancelAtPeriodEnd && existing.CurrentPeriodEndUtc == current.PeriodEnd;
        return unchanged ? "Unchanged" : "Updated";
    }
}
