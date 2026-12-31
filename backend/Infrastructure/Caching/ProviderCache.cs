using System.Net.Http.Headers;
using backend.Features.Markets.Exceptions;
using Microsoft.Extensions.Caching.Memory;

namespace backend.Infrastructure.Caching;

public enum Provider { CoinMarketCap, AlternativeMe }

public enum CacheStatus { Miss, Hit, Stale }

public record CacheResult<T>(T Value, DateTimeOffset? ExpiresAt = null, CacheStatus Status = CacheStatus.Miss);

public sealed class ProviderCache(IMemoryCache memory, IConfiguration configuration, TimeProvider clock,
    ILogger<ProviderCache> logger)
{
    private readonly Lock _gate = new();
    private readonly TimeSpan _staleWindow = configuration.GetValue<TimeSpan>("ProviderCache:CoinMarketCapStaleWindow");

    private static string Operation(Provider provider, string key) =>
        provider == Provider.AlternativeMe ? "Sentiment" :
        key.StartsWith("coins:", StringComparison.Ordinal) ? "Listings" : "Quote";

    private void LogLookup(Provider provider, string operation, string status) =>
        logger.LogInformation(new EventId(4004, "ProviderCache"),
            "ProviderCache Provider={Provider} Operation={Operation} CacheStatus={CacheStatus} TraceId={TraceId}",
            provider, operation, status, System.Diagnostics.Activity.Current?.TraceId);

    public CacheResult<T>? GetRetainedMarketData<T>(string key) where T : class
    {
        if (!memory.TryGetValue((Provider.CoinMarketCap, key), out CacheResult<T>? cached)
            || cached?.ExpiresAt is not DateTimeOffset expiresAt)
            return null;

        var now = clock.GetUtcNow();
        var status = now < expiresAt ? CacheStatus.Hit : CacheStatus.Stale;
        if (status == CacheStatus.Stale && now >= expiresAt + _staleWindow) return null;
        LogLookup(Provider.CoinMarketCap, Operation(Provider.CoinMarketCap, key), status.ToString());
        return cached with { Status = status };
    }

    public async Task<CacheResult<T>?> GetAsync<T>(Provider provider, string key, Func<Task<T?>> fetch,
        CancellationToken token, Func<T, DateTimeOffset>? updatedAt = null)
        where T : class
    {
        var cacheKey = (provider, key);
        var operation = Operation(provider, key);
        var ownRequest = new Lazy<Task<CacheResult<T>?>>(() => FetchAsync(provider, key, fetch, updatedAt));
        while (true)
        {
            token.ThrowIfCancellationRequested();
            Lazy<Task<CacheResult<T>?>>? request = null;
            CacheResult<T>? hit = null;
            long cooldown = 0;
            lock (_gate)
            {
                if (memory.TryGetValue(cacheKey, out CacheResult<T>? cached) && cached?.ExpiresAt > clock.GetUtcNow())
                    hit = cached;
                else
                {
                    cooldown = CooldownSeconds(provider);
                    if (cooldown <= 0)
                        request = memory.GetOrCreate((cacheKey, "pending"), _ => ownRequest);
                }
            }

            // Logging and the shared fetch both run outside the lock.
            if (hit is not null)
            {
                LogLookup(provider, operation, "Hit");
                return hit with { Status = CacheStatus.Hit };
            }
            if (request is null) throw CooldownError(provider, operation, cooldown);
            LogLookup(provider, operation, request == ownRequest ? "Miss" : "Shared");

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
                // An older listing cannot turn a newer expired quote into a fresh hit.
                if (current.ExpiresAt > clock.GetUtcNow()) return current with { Status = CacheStatus.Hit };
                return new CacheResult<T>(value, expiresAt);
            }

            var retainUntil = expiresAt;
            if (provider == Provider.CoinMarketCap && _staleWindow > TimeSpan.Zero)
                retainUntil += _staleWindow;

            return memory.Set(cacheKey, new CacheResult<T>(value, expiresAt), retainUntil);
        }
    }

    private async Task<CacheResult<T>?> FetchAsync<T>(Provider provider, string key, Func<Task<T?>> fetch,
        Func<T, DateTimeOffset>? updatedAt) where T : class
    {
        var cacheKey = (provider, key);
        try
        {
            var result = await fetch();
            if (result is null)
            {
                // A successful lookup reporting no data supersedes an expired result.
                lock (_gate)
                {
                    if (memory.TryGetValue(cacheKey, out CacheResult<T>? old) && old?.ExpiresAt <= clock.GetUtcNow())
                        memory.Remove(cacheKey);
                }
                return null;
            }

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

    private long CooldownSeconds(Provider provider) =>
        memory.TryGetValue(provider, out DateTimeOffset retryAt)
            ? (long)Math.Ceiling((retryAt - clock.GetUtcNow()).TotalSeconds) : 0;

    private MarketDataProviderRateLimitException CooldownError(Provider provider, string operation, long seconds)
    {
        ProviderLog.Blocked(logger, provider, operation, "Cooldown", seconds);
        return new MarketDataProviderRateLimitException(seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public void CheckCooldown(Provider provider, string operation)
    {
        var seconds = CooldownSeconds(provider);
        if (seconds > 0) throw CooldownError(provider, operation, seconds);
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
