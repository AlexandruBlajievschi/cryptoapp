using backend.Features.Watchlists.CreateWatchlist;
using backend.Infrastructure.Caching;
using backend.Infrastructure.Logging;
using backend.Infrastructure.Configuration;
using backend.Infrastructure.ExternalApis.Stripe;
using backend.ExceptionHandling;
using backend.Features.Auth;
using backend.Features.Billing;
using backend.Features.Billing.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using backend.Features.Auth.Entities;
using backend.Features.Auth.Register;
using backend.Features.Learning;
using backend.Features.Markets;
using backend.Features.Markets.GetCoins;
using backend.Features.Markets.GetCoinById;
using backend.Features.Portfolio;
using backend.Features.Portfolio.GetTransactions;
using backend.Features.Portfolio.CreateTransaction;
using backend.Features.Watchlists;
using backend.Features.Watchlists.AddCoin;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Infrastructure.ExternalApis.AlternativeMe;
using backend.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    LocalEnvironmentConfiguration.LoadLocalEnv(builder.Configuration, builder.Environment.ContentRootPath);
}

builder.Logging.AddProviderFiles(builder.Configuration, builder.Environment.ContentRootPath);

// Add services to the container.
builder.Services.AddOpenApi();
builder.Services.AddStripeOptions();
builder.Services.AddSingleton(sp =>
    new Stripe.StripeClient(sp.GetRequiredService<IOptions<StripeOptions>>().Value.SecretKey));
builder.Services.AddSingleton(sp => new Stripe.Checkout.SessionService(sp.GetRequiredService<Stripe.StripeClient>()));
builder.Services.AddSingleton(sp => new Stripe.SubscriptionService(sp.GetRequiredService<Stripe.StripeClient>()));
// Disable automatic retries for portal creation without changing Checkout or webhook lookups.
builder.Services.AddSingleton(sp => new Stripe.BillingPortal.SessionService(new Stripe.StripeClient(
    sp.GetRequiredService<IOptions<StripeOptions>>().Value.SecretKey,
    httpClient: new Stripe.SystemNetHttpClient(maxNetworkRetries: 0))));
builder.Services.AddSingleton<StripePortalClient>();
builder.Services.AddSingleton<StripeSubscriptionClient>();
builder.Services.AddSingleton<StripeWebhookVerifier>();
builder.Services.AddSingleton<IStripeCheckoutClient, StripeCheckoutClient>();
builder.Services.AddScoped<BillingService>();
builder.Services.AddKeyedSingleton<StripeSubscriptionClient>("recovery", (sp, _) =>
{
    var client = new Stripe.StripeClient(sp.GetRequiredService<IOptions<StripeOptions>>().Value.SecretKey,
        httpClient: new Stripe.SystemNetHttpClient(maxNetworkRetries: 0));
    return new StripeSubscriptionClient(new Stripe.SubscriptionService(client),
        sp.GetRequiredService<ILogger<StripeSubscriptionClient>>());
});
builder.Services.AddScoped<SubscriptionSynchronizer>();
builder.Services.AddScoped<SubscriptionReconciliationService>();
builder.Services.AddOptions<SubscriptionReconciliationOptions>()
    .BindConfiguration("SubscriptionReconciliation")
    .Validate(o => o.Interval >= TimeSpan.FromMinutes(1) && o.Interval <= TimeSpan.FromDays(1)
        && o.BatchSize is >= 1 and <= 100 && o.Spacing >= TimeSpan.FromSeconds(1)
        && o.Spacing <= TimeSpan.FromMinutes(1), "Invalid subscription reconciliation settings.")
    .ValidateOnStart();
builder.Services.AddHostedService<SubscriptionReconciliationWorker>();
builder.Services.AddScoped<IAuthorizationHandler, PremiumAuthorizationHandler>();
builder.Services.AddAuthorizationBuilder().AddPolicy(PremiumRequirement.Policy, policy =>
    policy.RequireAuthenticatedUser().AddRequirements(new PremiumRequirement()));
builder.Services.AddControllersWithViews(); // Includes MVC antiforgery filters.
builder.Services.AddAntiforgery();
builder.Services.AddIdentity<AppUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
})
    .AddEntityFrameworkStores<AppDbContext>();

var lifetimeDays = builder.Configuration.GetValue<int>("Authentication:CookieLifetimeDays");
if (lifetimeDays is < 7 or > 14)
{
    throw new InvalidOperationException("Authentication:CookieLifetimeDays must be between 7 and 14.");
}

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromDays(lifetimeDays);
    options.SlidingExpiration = false;
    options.Events.OnValidatePrincipal = async context =>
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        // A successful stamp check normally renews the ticket, even with sliding expiry off.
        context.ShouldRenew = false;
    };
});
builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(DatabaseConfiguration.GetConnectionString(builder.Configuration));
    options.UseSeeding((context, _) => LearningSeeder.Seed(context));
    options.UseAsyncSeeding((context, _, cancellationToken) => LearningSeeder.SeedAsync(context, cancellationToken));
});
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<RegisterRequestValidator>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ProviderCache>();
builder.Services.AddSingleton<CoinMarketCapCircuitBreaker>();
builder.Services.AddScoped<MarketService>();
builder.Services.AddScoped<SentimentService>();
builder.Services.AddHttpClient<AlternativeMeClient>(client =>
{
    client.BaseAddress = new Uri("https://api.alternative.me/");
    client.Timeout = TimeSpan.FromSeconds(5);
})
    .RemoveAllLoggers()
    .RedactLoggedHeaders(_ => true);
builder.Services.AddScoped<LearningService>();
builder.Services.AddScoped<ProgressService>();
builder.Services.AddScoped<PortfolioService>();
builder.Services.AddScoped<GetTransactionsRequestValidator>();
builder.Services.AddScoped<CreateTransactionRequestValidator>();
builder.Services.AddScoped<WatchlistService>();
builder.Services.AddScoped<CreateWatchlistRequestValidator>();
builder.Services.AddScoped<AddCoinRequestValidator>();
builder.Services.AddScoped<GetMarketCoinsRequestValidator>();
builder.Services.AddScoped<GetMarketCoinRequestValidator>();
builder.Services.AddOptions<CoinMarketCapOptions>()
    .BindConfiguration("CoinMarketCap")
    .Validate(options => options.HasValidCircuitSettings(), "Invalid CoinMarketCap circuit breaker settings.")
    .Validate(options => options.HasValidRetrySettings(), "Invalid CoinMarketCap timeout or retry settings.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.ApiKey)
        && options.ApiKey.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'),
        "A valid CoinMarketCap:ApiKey is required.")
    .ValidateOnStart();
builder.Services.AddHttpClient<CoinMarketCapClient>((services, client) =>
{
    var options = services.GetRequiredService<IOptions<CoinMarketCapOptions>>().Value;
    client.BaseAddress = new Uri("https://pro-api.coinmarketcap.com/v3/cryptocurrency/");
    client.DefaultRequestHeaders.Add("X-CMC_PRO_API_KEY", options.ApiKey);
    client.Timeout = options.AttemptTimeout;
})
    .RemoveAllLoggers()
    .RedactLoggedHeaders(_ => true)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await context.Database.MigrateAsync();
}

app.UseExceptionHandler();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapGet("/api/billing/premium-check", () => TypedResults.Ok(new { data = new { allowed = true } }))
        .RequireAuthorization(PremiumRequirement.Policy)
        .WithTags("Billing");
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "v1");
    });
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();


app.Run();
public partial class Program { }
