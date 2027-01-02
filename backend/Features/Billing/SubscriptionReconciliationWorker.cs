using backend.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace backend.Features.Billing;

public sealed class SubscriptionReconciliationWorker(IServiceScopeFactory scopes,
    IOptions<SubscriptionReconciliationOptions> settings, TimeProvider clock,
    ILogger<SubscriptionReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Value.Enabled) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunAsLeaderAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // Never include provider payloads or database exception details.
                BillingLog.Recovery(logger, "PassFailed");
            }

            await Task.Delay(settings.Value.Interval, clock, stoppingToken);
        }
    }

    private async Task RunAsLeaderAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Keep the session lock between passes so staggered API starts cannot multiply traffic.
        // Closing this dedicated, unpooled session releases the lock even on cancellation.
        var connectionString = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Pooling = false,
            KeepAlive = 30
        };
        await using var leader = new NpgsqlConnection(connectionString.ConnectionString);
        await leader.OpenAsync(ct);
        await using var acquire = new NpgsqlCommand("SELECT pg_try_advisory_lock(4101, 1)", leader);
        if (await acquire.ExecuteScalarAsync(ct) is not true) return;

        while (!ct.IsCancellationRequested)
        {
            await using var probe = new NpgsqlCommand("SELECT 1", leader);
            await probe.ExecuteScalarAsync(ct);
            await using var pass = scopes.CreateAsyncScope();
            await pass.ServiceProvider.GetRequiredService<SubscriptionReconciliationService>().RunAsync(ct);
            await Task.Delay(settings.Value.Interval, clock, ct);
        }
    }
}
