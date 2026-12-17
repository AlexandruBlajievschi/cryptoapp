using System.Net;
using System.Text.Json;
using backend.Features.Learning.Entities;
using backend.Features.Learning.Seeding;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Learning;

public class LearningEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _database;
    private ApiWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public LearningEndpointTests(PostgreSqlFixture database)
    {
        _database = database;
    }

    public async Task InitializeAsync()
    {
        _factory = await _database.CreateFactoryAsync();
        _client = ApiWebApplicationFactory.CreateApiClient(_factory);
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Lesson tests arrange their own records. Keep the seeded glossary for the public read test.
        await context.Lessons.ExecuteDeleteAsync();
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task GetGlossary_ReturnsAllPublicTermsInAlphabeticalOrder()
    {
        var expected = LearningSeedCatalog.Load().GlossaryTerms.OrderBy(term => term.Term, StringComparer.Ordinal);

        using var response = await _client.GetAsync("/api/learning/glossary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var terms = json.RootElement.GetProperty("data").EnumerateArray().ToArray();
        Assert.Equal(expected.Select(term => term.Term), terms.Select(term => term.GetProperty("term").GetString()));
        Assert.Equal(expected.Select(term => term.Definition), terms.Select(term => term.GetProperty("definition").GetString()));
        Assert.All(terms, term =>
        {
            Assert.True(term.GetProperty("id").GetInt32() > 0);
            Assert.Equal(3, term.EnumerateObject().Count());
        });
    }

    [Fact]
    public async Task GetGlossary_ReturnsEmptyArrayWhenNoTermsExist()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.GlossaryTerms.ExecuteDeleteAsync();
        }

        using var response = await _client.GetAsync("/api/learning/glossary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task GetLessons_ReturnsPublicSummariesOrderedBySortOrderThenId()
    {
        await SeedLessonsAsync(
            new Lesson { Id = 30, Slug = "last", Title = "Last lesson", Content = "Full last lesson", SortOrder = 2 },
            new Lesson { Id = 20, Slug = "second", Title = "Second lesson", Content = "Full second lesson", SortOrder = 1 },
            new Lesson { Id = 10, Slug = "first", Title = "First lesson", Content = "Full first lesson", SortOrder = 1 });

        using var response = await _client.GetAsync("/api/learning/lessons");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lessons = json.RootElement.GetProperty("data").EnumerateArray().ToArray();
        Assert.Equal(new[] { 10, 20, 30 }, lessons.Select(lesson => lesson.GetProperty("id").GetInt32()));
        Assert.Equal(new[] { "first", "second", "last" }, lessons.Select(lesson => lesson.GetProperty("slug").GetString()));
        Assert.Equal(new[] { "First lesson", "Second lesson", "Last lesson" }, lessons.Select(lesson => lesson.GetProperty("title").GetString()));
        Assert.Equal(new[] { 1, 1, 2 }, lessons.Select(lesson => lesson.GetProperty("sortOrder").GetInt32()));
        Assert.All(lessons, lesson =>
        {
            Assert.Equal(4, lesson.EnumerateObject().Count());
            Assert.False(lesson.TryGetProperty("content", out _));
        });
    }

    [Fact]
    public async Task GetLessons_ReturnsEmptyArrayWhenNoLessonsExist()
    {
        using var response = await _client.GetAsync("/api/learning/lessons");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task GetLessonBySlug_ReturnsPublicLessonWithMarkdownContent()
    {
        const string content = "## Blockchain\n\nA shared record of transactions.";
        await SeedLessonsAsync(
            new Lesson { Id = 10, Slug = "what-is-crypto", Title = "What is crypto?", Content = "Another lesson", SortOrder = 1 },
            new Lesson { Id = 20, Slug = "blockchain", Title = "Blockchain", Content = content, SortOrder = 2 });

        using var response = await _client.GetAsync("/api/learning/lessons/blockchain");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lesson = json.RootElement.GetProperty("data");
        Assert.Equal(20, lesson.GetProperty("id").GetInt32());
        Assert.Equal("blockchain", lesson.GetProperty("slug").GetString());
        Assert.Equal("Blockchain", lesson.GetProperty("title").GetString());
        Assert.Equal(2, lesson.GetProperty("sortOrder").GetInt32());
        Assert.Equal(content, lesson.GetProperty("content").GetString());
        Assert.Equal(5, lesson.EnumerateObject().Count());
    }

    [Theory]
    [InlineData("unknown-lesson")]
    [InlineData("block")]
    [InlineData("BLOCKCHAIN")]
    public async Task GetLessonBySlug_Returns404ForUnknownOrNonmatchingSlug(string slug)
    {
        await SeedLessonsAsync(new Lesson
        {
            Slug = "blockchain", Title = "Blockchain", Content = "Lesson content", SortOrder = 2
        });

        using var response = await _client.GetAsync($"/api/learning/lessons/{slug}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(404, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Lesson not found.", json.RootElement.GetProperty("title").GetString());
        Assert.False(json.RootElement.TryGetProperty("data", out _));
    }

    [Fact]
    public async Task OpenApi_IncludesLessonAndGlossaryRoutesAndSlugParameter()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = json.RootElement.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/Learning/lessons").TryGetProperty("get", out _));
        Assert.True(paths.GetProperty("/api/Learning/glossary").TryGetProperty("get", out _));
        var detail = paths.GetProperty("/api/Learning/lessons/{slug}").GetProperty("get");
        Assert.Contains(detail.GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "slug"
                && parameter.GetProperty("in").GetString() == "path"
                && parameter.GetProperty("required").GetBoolean());
    }

    private async Task SeedLessonsAsync(params Lesson[] lessons)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Lessons.AddRange(lessons);
        await context.SaveChangesAsync();
    }
}
