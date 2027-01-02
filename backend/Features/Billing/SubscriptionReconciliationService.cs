using System.Diagnostics;
using System.Net;
using backend.Infrastructure.ExternalApis.Stripe;
using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Features.Billing;

public sealed class SubscriptionReconciliationService(AppDbContext db, IServiceScopeFactory scopes,
    IOptions<SubscriptionReconciliationOptions> settings, TimeProvider clock,
    ILogger<SubscriptionReconciliationService> logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        BillingLog.Recovery(logger, "Started");
        var options = settings.Value;
        var updated = 0;
        var unchanged = 0;
        var failed = 0;
        var throttles = 0;
        var delay = TimeSpan.Zero;
        await foreach (var id in EligibleIdsAsync(ct))
        {
            await Task.Delay(delay, clock, ct);
            delay = options.Spacing;
            // Discard the change tracker after every attempt, including failed saves.
            await using var scope = scopes.CreateAsyncScope();
            var sync = scope.ServiceProvider.GetRequiredService<SubscriptionSynchronizer>();
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                var result = await sync.ReconcileAsync(id, deadline.Token);
                if (result == SyncResult.Updated) updated++;
                if (result == SyncResult.Unchanged) unchanged++;
                throttles = 0;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                failed++;
                BillingLog.Recovery(logger, "Timeout");
            }
            catch (InvalidWebhookException)
            {
                failed++;
                BillingLog.Recovery(logger, "ValidationFailed");
            }
            catch (SubscriptionUnavailableException error)
            {
                failed++;
                if (error.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    BillingLog.Recovery(logger, "AuthenticationFailed");
                    break;
                }
                if (error.Status == HttpStatusCode.TooManyRequests)
                {
                    var backoff = TimeSpan.FromSeconds(5 * Math.Pow(2, Math.Min(throttles++, 5)) + Random.Shared.Next(5));
                    var cooldown = error.RetryAfter > backoff ? error.RetryAfter.Value : backoff;
                    BillingLog.Recovery(logger, "RateLimited", (long)Math.Ceiling(cooldown.TotalSeconds));
                    await Task.Delay(cooldown, clock, ct);
                }
                else BillingLog.Recovery(logger, "ProviderFailed");
            }
            catch (Exception error) when (error is DbUpdateException or System.Data.Common.DbException)
            {
                ct.ThrowIfCancellationRequested();
                failed++;
                BillingLog.Recovery(logger, "PersistenceFailed");
            }
        }
        BillingLog.Summary(logger, updated, unchanged, failed, started);
    }

    private async IAsyncEnumerable<string> EligibleIdsAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        Guid? cursor = null;

        // Freeze the upper bound so continuous inserts cannot prolong a pass indefinitely.
        var eligible = db.BillingSubscriptions.AsNoTracking()
            .Where(s => s.Status != "canceled" && s.Status != "incomplete_expired");
        var last = await eligible.OrderByDescending(s => s.Id).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        while (last.HasValue && cursor != last)
        {
            var page = eligible.Where(s => s.Id.CompareTo(last.Value) <= 0);
            if (cursor.HasValue) page = page.Where(s => s.Id.CompareTo(cursor.Value) > 0);
            var batch = await page.OrderBy(s => s.Id).Take(settings.Value.BatchSize)
                .Select(s => new { s.Id, s.StripeSubscriptionId }).ToListAsync(ct);
            if (batch.Count == 0) break;
            foreach (var row in batch) yield return row.StripeSubscriptionId;
            cursor = batch[^1].Id;
        }
    }
}
