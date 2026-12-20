using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace backend.Test.Integration.Features.Auth;

public class AuthEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private const string Email = "learner@example.test";
    private readonly string _password = $"Test!9{Guid.NewGuid():N}";
    private readonly PostgreSqlFixture _database;
    private ApiWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public AuthEndpointTests(PostgreSqlFixture database)
    {
        _database = database;
    }

    public async Task InitializeAsync()
    {
        _factory = await _database.CreateFactoryAsync();
        _client = ApiWebApplicationFactory.CreateApiClient(_factory);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task RefreshTokenAsync()
    {
        var response = await _client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        var data = response.GetProperty("data");
        var header = data.GetProperty("headerName").GetString()!;
        _client.DefaultRequestHeaders.Remove(header);
        _client.DefaultRequestHeaders.Add(header, data.GetProperty("requestToken").GetString());
    }

    private async Task RegisterAsync()
    {
        await RefreshTokenAsync();
        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email = Email, password = _password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Register_StoresHashAndRejectsDuplicateEmailRegardlessOfCase()
    {
        await RegisterAsync();
        var duplicate = await _client.PostAsJsonAsync("/api/auth/register",
            new { email = Email.ToUpperInvariant(), password = _password });

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/me")).StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        var account = await db.Users.AsNoTracking().SingleAsync();
        Assert.Equal(Email, account.Email);
        Assert.False(string.IsNullOrEmpty(account.PasswordHash));
        Assert.NotEqual(_password, account.PasswordHash);
        var list = await db.Watchlists.Include(w => w.Items).SingleAsync();
        Assert.Equal(account.Id, list.UserId);
        Assert.True(list.IsDefault);
        Assert.Equal("My Watchlist", list.Name);
        Assert.Empty(list.Items);
    }

    [Fact]
    public async Task Register_WatchlistFailureRollsBackIdentityAccount()
    {
        // Only this test's disposable database rejects the watchlist insert.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Watchlists" ADD CONSTRAINT reject_insert CHECK (FALSE)
            """);
        await RefreshTokenAsync();
        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email = Email, password = _password });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(await db.Users.AnyAsync());
        Assert.False(await db.Watchlists.AnyAsync());
    }

    [Theory]
    [InlineData("invalid", "ValidExample!123", "Email")]
    [InlineData(Email, "weak", "Password")]
    public async Task Register_InvalidInputReturnsFieldErrors(string email, string password, string field)
    {
        await RefreshTokenAsync();
        var response = await _client.PostAsJsonAsync("/api/auth/register", new { email, password });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Watchlists.AnyAsync());
    }

    [Fact]
    public async Task Login_WrongPasswordAndUnknownAccountHaveSameFailure()
    {
        await RegisterAsync();
        foreach (var email in new[] { Email, "unknown@example.test" })
        {
            var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "wrong" });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Invalid email or password.", problem.GetProperty("title").GetString());
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Login_OnlyPersistsOnRequestAndLogoutEndsSession(bool? rememberMe)
    {
        await RegisterAsync();
        var request = new Dictionary<string, object> { ["email"] = Email, ["password"] = _password };
        if (rememberMe.HasValue)
        {
            request["rememberMe"] = rememberMe.Value;
        }

        var login = await _client.PostAsJsonAsync("/api/auth/login", request);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var options = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var cookies = SetCookieHeaderValue.ParseList(login.Headers.GetValues("Set-Cookie").ToList());
        var cookie = Assert.Single(cookies, item => item.Name.Value == options.Cookie.Name);
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
        Assert.Equal(rememberMe == true, cookie.Expires.HasValue);
        if (rememberMe == true)
        {
            var expected = DateTimeOffset.UtcNow + options.ExpireTimeSpan;
            Assert.InRange(cookie.Expires!.Value, expected.AddMinutes(-1), expected.AddMinutes(1));
        }

        var profile = await _client.GetFromJsonAsync<JsonElement>("/api/me");
        var data = profile.GetProperty("data");
        Assert.Equal(Email, data.GetProperty("email").GetString());
        Assert.False(string.IsNullOrEmpty(data.GetProperty("id").GetString()));
        Assert.Equal(2, data.EnumerateObject().Count());

        // The guest token is no longer valid for this signed-in user.
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync("/api/auth/logout", null)).StatusCode);
        await RefreshTokenAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Login_ActivityCannotExtendFixedExpiry()
    {
        var options = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var days = _factory.Services.GetRequiredService<IConfiguration>().GetValue<int>("Authentication:CookieLifetimeDays");
        var clock = new TestClock();
        options.TimeProvider = clock;
        await RegisterAsync();
        var login = await _client.PostAsJsonAsync("/api/auth/login",
            new { email = Email, password = _password, rememberMe = true });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        clock.Now = clock.Now.AddDays(days).AddMinutes(-1);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/me")).StatusCode);
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/me")).StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/register")]
    [InlineData("/api/auth/login")]
    public async Task AuthPost_RequiresAntiforgeryToken(string path)
    {
        var body = new { email = Email, password = _password };
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(path, body)).StatusCode);
        await RefreshTokenAsync();
        _client.DefaultRequestHeaders.Clear();
        _client.DefaultRequestHeaders.Add("RequestVerificationToken", "invalid");
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(path, body)).StatusCode);
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
