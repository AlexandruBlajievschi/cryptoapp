using backend.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;

namespace backend.Test.TestDoubles;

public class ApiWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string? _connectionString;
    private readonly Action<IServiceCollection>? _configureServices;

    public ApiWebApplicationFactory(string? connectionString = null,
        Action<IServiceCollection>? configureServices = null)
    {
        _connectionString = connectionString;
        _configureServices = configureServices;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["SubscriptionReconciliation:Enabled"] = "false",
                ["FileLogging:Enabled"] = "false",
                ["Database:ApplyMigrationsOnStartup"] = "false",
                // Development hosts must never use a developer's local provider credentials.
                ["CoinMarketCap:ApiKey"] = "fake-cmc-key",
                ["Stripe:SecretKey"] = "sk_test_fake",
                ["Stripe:WebhookSecret"] = "whsec_fake",
                ["Stripe:ProductId"] = "prod_fake",
                ["Stripe:FrontendOrigin"] = "http://localhost:5173",
                ["Stripe:PriceId"] = "price_fake"
            }));
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddConsole();
        });
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options =>
            {
                options.UseNpgsql(_connectionString
                    ?? throw new InvalidOperationException("Database tests require a Testcontainers connection string."));
                options.UseSeeding((context, _) => LearningSeeder.Seed(context));
                options.UseAsyncSeeding((context, _, cancellationToken) => LearningSeeder.SeedAsync(context, cancellationToken));
            });
            _configureServices?.Invoke(services);
        });
    }

    public static HttpClient CreateApiClient(WebApplicationFactory<Program> factory)
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }
}
