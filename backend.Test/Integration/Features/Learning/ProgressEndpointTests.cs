using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Features.Learning.Contracts;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Learning;

public class ProgressEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private const string Progress = "/api/me/progress";

    private static async Task RefreshToken(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        var data = response.GetProperty("data");
        var header = data.GetProperty("headerName").GetString()!;
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, data.GetProperty("requestToken").GetString());
    }

    private static async Task Login(HttpClient client, string email, string password, bool register = true)
    {
        await RefreshToken(client);
        var body = new { email, password };
        if (register)
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode);
        await RefreshToken(client);
    }

    private static async Task<ProgressDto> Read(HttpClient client, string query = "")
    {
        var json = await client.GetFromJsonAsync<JsonElement>(Progress + query);
        return json.GetProperty("data").Deserialize<ProgressDto>(JsonSerializerOptions.Web)!;
    }

    [Fact]
    public async Task LessonRetriesPreserveFirstCompletionAndAccountsStayIsolated()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var a = ApiWebApplicationFactory.CreateApiClient(factory);
        using var b = ApiWebApplicationFactory.CreateApiClient(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ids = await db.Lessons.OrderBy(l => l.Id).Select(l => l.Id).Take(2).ToArrayAsync();
        var path = $"{Progress}/lessons/{ids[0]}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.GetAsync(Progress)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.PutAsync(path, null)).StatusCode);

        var password = $"Test!9{Guid.NewGuid():N}";
        await Login(a, "a@example.test", password);
        Assert.Empty((await Read(a)).CompletedLessonIds);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PutAsync(Progress + "/lessons/-1", null)).StatusCode);
        a.DefaultRequestHeaders.Clear();
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PutAsync(path, null)).StatusCode);
        await RefreshToken(a);
        Assert.Empty((await Read(a)).CompletedLessonIds);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => a.PutAsync(path, null)));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        var first = await db.LessonProgress.AsNoTracking().SingleAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await a.PutAsync(path, null)).StatusCode);
        Assert.Equal(first.CompletedAtUtc, (await db.LessonProgress.AsNoTracking().SingleAsync()).CompletedAtUtc);

        await Login(b, "b@example.test", password);
        Assert.Empty((await Read(b, $"?userId={first.UserId}")).CompletedLessonIds);
        var other = $"{Progress}/lessons/{ids[1]}?userId={first.UserId}";
        Assert.Equal(HttpStatusCode.NoContent, (await b.PutAsync(other, null)).StatusCode);
        Assert.Equal(ids[1], Assert.Single((await Read(b)).CompletedLessonIds));
        Assert.Equal(HttpStatusCode.NoContent, (await b.PutAsync(path, null)).StatusCode);
        Assert.Equal(ids, (await Read(b)).CompletedLessonIds);

        Assert.Equal(HttpStatusCode.NoContent, (await a.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.GetAsync(Progress)).StatusCode);
        await Login(a, "a@example.test", password, false);
        Assert.Equal(ids[0], Assert.Single((await Read(a)).CompletedLessonIds));
    }

    [Fact]
    public async Task OnlyValidSignedInAttemptsSaveCompletionEvenWithZeroCorrect()
    {
        await using var factory = await database.CreateFactoryAsync();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var quiz = await db.Quizzes.Include(q => q.Questions).ThenInclude(q => q.Options).SingleAsync();
        var path = $"/api/learning/quizzes/{quiz.Id}/submissions";
        var body = new
        {
            answers = quiz.Questions.Select(q => new
            {
                questionId = q.Id, selectedOptionId = q.Options.First(o => !o.IsCorrect).Id
            })
        };
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(path, body)).StatusCode);
        Assert.Empty(await db.QuizProgress.ToListAsync());

        var password = $"Test!9{Guid.NewGuid():N}";
        await Login(client, "a@example.test", password);
        client.DefaultRequestHeaders.Clear();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, body)).StatusCode);
        await RefreshToken(client);
        var invalid = await client.PostAsJsonAsync(path, new { answers = Array.Empty<int>() });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Empty((await Read(client)).CompletedQuizIds);

        var attempts = await Task.WhenAll(client.PostAsJsonAsync(path, body), client.PostAsJsonAsync(path, body));
        Assert.All(attempts, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Single(await db.QuizProgress.ToListAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        await Login(client, "a@example.test", password, false);
        Assert.Equal(quiz.Id, Assert.Single((await Read(client)).CompletedQuizIds));
        using var other = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(other, "b@example.test", password);
        Assert.Empty((await Read(other)).CompletedQuizIds);
    }
}
