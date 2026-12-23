using backend.Infrastructure.ExternalApis.Stripe;
using Microsoft.Extensions.Caching.Memory;

namespace backend.Features.Billing;

public class BillingService(IStripeCheckoutClient stripe, IMemoryCache cache)
{
    // Bounded lock count even if many different accounts initiate checkout.
    private readonly SemaphoreSlim[] _locks = Enumerable.Range(0, 128)
        .Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private record Attempt(string Key, string? SessionId = null);

    // A null URL means Stripe already completed the previous checkout.
    public async Task<string?> StartCheckoutAsync(string userId, CancellationToken ct)
    {
        var gate = _locks[(uint)userId.GetHashCode() % _locks.Length];
        await gate.WaitAsync(ct);
        try
        {
            var cacheKey = (typeof(Attempt), userId);
            cache.TryGetValue<Attempt>(cacheKey, out var attempt);
            if (attempt?.SessionId is { } id)
            {
                var current = await stripe.GetAsync(id, userId, ct);
                if (current.Status == "complete") return null;
                if (current.Status == "open") return current.Url;
                attempt = null; // Only expired sessions can be replaced.
            }

            // Save the key before sending so a timeout can be retried safely.
            attempt ??= cache.Set(cacheKey, new Attempt(Guid.NewGuid().ToString("N")), TimeSpan.FromMinutes(15));
            var created = await stripe.CreateAsync(userId, attempt.Key, ct);
            cache.Set(cacheKey, attempt with { SessionId = created.Id }, TimeSpan.FromHours(24));
            return created.Url;
        }
        finally
        {
            gate.Release();
        }
    }
}
