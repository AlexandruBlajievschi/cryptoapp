using System.Net.Http.Headers;
using backend.Features.Markets.Exceptions;
using Microsoft.Extensions.Caching.Memory;

namespace backend.Infrastructure.Caching;

public enum Provider { CoinMarketCap, AlternativeMe }

public record CacheResult<T>(T Value, DateTimeOffset? ExpiresAt = null, bool IsHit = false);

public sealed class ProviderCache(IMemoryCache memory, IConfiguration configuration, TimeProvider clock)
{
    private readonly Lock _gate = new();

    public async Task<CacheResult<T>?> GetAsync<T>(Provider provider, string key, Func<Task<T?>> fetch,
        CancellationToken token, Func<T, DateTimeOffset>? updatedAt = null)
        where T : class
    {
        var cacheKey = (provider, key);
        var ownRequest = new Lazy<Task<CacheResult<T>?>>(() => FetchAsync(provider, key, fetch, updatedAt));
        while (true)
        {
            token.ThrowIfCancellationRequested();
            Lazy<Task<CacheResult<T>?>> request;
            lock (_gate)
            {
                if (memory.TryGetValue(cacheKey, out CacheResult<T>? cached) && cached is not null)
                    return cached with { IsHit = true };

                CheckCooldown(provider);

                // Share one fetch per key. The network call starts outside the lock.
                request = memory.GetOrCreate((cacheKey, "pending"), _ => ownRequest)!;
            }

            try
            {
                return await request.Value.WaitAsync(token);
            }
            catch (OperationCanceledException) when (request != ownRequest && !token.IsCancellationRequested)
            {
                // The original caller disconnected. Try again with this caller's token.
            }
        }
    }

    public CacheResult<T> Set<T>(Provider provider, string key, T value, DateTimeOffset expiresAt,
        Func<T, DateTimeOffset>? updatedAt = null) where T : class
    {
        var cacheKey = (provider, key);
        lock (_gate)
        {
            // Listing and detail requests can finish in either order.
            if (updatedAt is not null && memory.TryGetValue(cacheKey, out CacheResult<T>? current)
                && current is not null && updatedAt(current.Value) > updatedAt(value))
            {
                return current with { IsHit = true };
            }

            return memory.Set(cacheKey, new CacheResult<T>(value, expiresAt), expiresAt);
        }
    }

    private async Task<CacheResult<T>?> FetchAsync<T>(Provider provider, string key, Func<Task<T?>> fetch,
        Func<T, DateTimeOffset>? updatedAt) where T : class
    {
        var cacheKey = (provider, key);
        try
        {
            var result = await fetch();
            if (result is null) return null;

            var lifetime = configuration.GetValue<TimeSpan>($"ProviderCache:{provider}");
            var expiresAt = clock.GetUtcNow().Add(lifetime);
            return Set(provider, key, result, expiresAt, updatedAt);
        }
        // CoinMarketCap publishes its cooldown immediately, before any retry delay.
        catch (MarketDataProviderRateLimitException exception) when (provider == Provider.AlternativeMe)
        {
            StartCooldown(provider, exception.RetryAfter);
            throw;
        }
        finally
        {
            memory.Remove((cacheKey, "pending"));
        }
    }

    public void CheckCooldown(Provider provider)
    {
        if (!memory.TryGetValue(provider, out DateTimeOffset retryAt)) return;
        var seconds = Math.Ceiling((retryAt - clock.GetUtcNow()).TotalSeconds);
        if (seconds > 0) throw new MarketDataProviderRateLimitException(seconds.ToString());
    }

    public TimeSpan StartCooldown(Provider provider, string? retryAfter)
    {
        RetryConditionHeaderValue.TryParse(retryAfter, out var retry);
        var fallback = configuration.GetValue<TimeSpan>("ProviderCache:RateLimitCooldown");
        var retryAt = retry?.Date ?? clock.GetUtcNow().Add(retry?.Delta ?? fallback);
        lock (_gate)
        {
            if (memory.TryGetValue(provider, out DateTimeOffset current) && current > retryAt)
                return current - clock.GetUtcNow();

            memory.Set(provider, retryAt, retryAt);
            return retryAt - clock.GetUtcNow();
        }
    }
}
