using backend.Features.Billing.Entities;
using backend.Infrastructure.ExternalApis.Stripe;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Features.Billing;

internal enum SyncResult { Created, Updated, Unchanged, Skipped, Duplicate }

public sealed class SubscriptionSynchronizer(AppDbContext db, StripeSubscriptionClient subscriptions,
    [FromKeyedServices("recovery")] StripeSubscriptionClient recovery, IOptions<StripeOptions> options,
    TimeProvider clock, ILogger<BillingService> logger)
{
    public async Task<bool> ProcessAsync(SubscriptionEvent notification, CancellationToken ct) =>
        await SynchronizeAsync(notification.SubscriptionId, notification, ct) != SyncResult.Duplicate;

    internal Task<SyncResult> ReconcileAsync(string id, CancellationToken ct) =>
        SynchronizeAsync(id, null, ct);

    private async Task<SyncResult> SynchronizeAsync(string id, SubscriptionEvent? notification, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize the lookup and write across API instances, including the first insert.
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({id}, 0))", ct);
        if (notification != null && await db.ProcessedStripeEvents.AnyAsync(e => e.EventId == notification.Id, ct))
            return SyncResult.Duplicate;

        var existing = await db.BillingSubscriptions.SingleOrDefaultAsync(s => s.StripeSubscriptionId == id, ct);
        if (notification is null && (existing is null || existing.Status is "canceled" or "incomplete_expired"))
            return SyncResult.Skipped;

        var client = notification is null ? recovery : subscriptions;
        var current = await client.GetAsync(id, ct);
        if (current.PriceId != options.Value.PriceId || current.ProductId != options.Value.ProductId ||
            string.IsNullOrWhiteSpace(current.UserId) ||
            (existing != null && (existing.UserId != current.UserId || existing.StripeCustomerId != current.CustomerId)) ||
            !await db.Users.AnyAsync(u => u.Id == current.UserId, ct))
        {
            throw new InvalidWebhookException();
        }

        // A new, unrecognized status cannot replace verified data during a background check.
        if (notification is null && current.Status is not ("active" or "trialing" or "past_due" or "unpaid"
            or "paused" or "incomplete" or "incomplete_expired" or "canceled"))
            throw new SubscriptionUnavailableException();

        var previousStatus = existing?.Status;
        var change = DescribeChange(existing, current);

        if (notification is null && change == SyncResult.Unchanged) return change;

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
        if (notification != null)
        {
            db.ProcessedStripeEvents.Add(new ProcessedStripeEvent
            {
                EventId = notification.Id,
                EventType = notification.Type,
                ProcessedAtUtc = now
            });
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        BillingLog.Sync(logger, previousStatus, current.Status, current.CancelAtPeriodEnd, change.ToString());
        return change;
    }

    private static SyncResult DescribeChange(BillingSubscription? existing, SubscriptionState current)
    {
        if (existing is null) return SyncResult.Created;

        // A later event can refresh UpdatedAtUtc without changing billing state.
        var unchanged = existing.Status == current.Status && existing.StripePriceId == current.PriceId &&
            existing.CancelAtPeriodEnd == current.CancelAtPeriodEnd && existing.CurrentPeriodEndUtc == current.PeriodEnd;
        return unchanged ? SyncResult.Unchanged : SyncResult.Updated;
    }
}
