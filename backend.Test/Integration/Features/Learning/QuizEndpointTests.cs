using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using backend.Features.Learning.Entities;
using backend.Features.Learning.SubmitQuiz;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Learning;

public class QuizEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _database;
    private ApiWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private Quiz _quiz = null!;

    public QuizEndpointTests(PostgreSqlFixture database) => _database = database;

    public async Task InitializeAsync()
    {
        _factory = await _database.CreateFactoryAsync();
        _client = ApiWebApplicationFactory.CreateApiClient(_factory);
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _quiz = await context.Quizzes.AsNoTracking().Include(quiz => quiz.Questions)
            .ThenInclude(question => question.Options).SingleAsync();
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory is not null) await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetQuiz_ReturnsOrderedQuestionsWithoutAnswerKey()
    {
        using var response = await _client.GetAsync("/api/learning/quizzes/crypto-basics");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var quiz = json.RootElement.GetProperty("data");
        Assert.Equal(_quiz.Id, quiz.GetProperty("id").GetInt32());
        var questions = quiz.GetProperty("questions").EnumerateArray().ToArray();
        Assert.Equal(Enumerable.Range(1, 5), questions.Select(question => question.GetProperty("sortOrder").GetInt32()));
        foreach (var question in questions)
        {
            Assert.Equal(new[] { "id", "options", "sortOrder", "text" }, question.EnumerateObject().Select(property => property.Name).Order());
            var options = question.GetProperty("options").EnumerateArray().ToArray();
            Assert.Equal(Enumerable.Range(1, 3), options.Select(option => option.GetProperty("sortOrder").GetInt32()));
            Assert.All(options, option => Assert.Equal(new[] { "id", "sortOrder", "text" },
                option.EnumerateObject().Select(property => property.Name).Order()));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public async Task SubmitQuiz_ReturnsServerGradedScoreAndExplanations(int correctCount)
    {
        var questions = _quiz.Questions.OrderBy(question => question.SortOrder).ToArray();
        var request = new SubmitQuizRequest
        {
            Answers = questions.Select((question, index) => (SubmitQuizAnswerRequest?)new SubmitQuizAnswerRequest
            {
                QuestionId = question.Id,
                SelectedOptionId = question.Options.First(option => option.IsCorrect == (index < correctCount)).Id
            }).Reverse().ToList()
        };

        using var response = await _client.PostAsJsonAsync($"/api/learning/quizzes/{_quiz.Id}/submissions", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = json.RootElement.GetProperty("data");
        Assert.Equal(_quiz.Id, result.GetProperty("quizId").GetInt32());
        Assert.Equal(correctCount, result.GetProperty("correctAnswers").GetInt32());
        Assert.Equal(5, result.GetProperty("totalQuestions").GetInt32());
        var feedback = result.GetProperty("answers").EnumerateArray().ToArray();
        Assert.Equal(questions.Select(question => question.Id), feedback.Select(answer => answer.GetProperty("questionId").GetInt32()));
        for (var index = 0; index < questions.Length; index++)
        {
            Assert.Equal(index < correctCount, feedback[index].GetProperty("isCorrect").GetBoolean());
            Assert.Equal(questions[index].Explanation, feedback[index].GetProperty("explanation").GetString());
            Assert.Equal(questions[index].Options.Single(option => option.IsCorrect).Id,
                feedback[index].GetProperty("correctOptionId").GetInt32());
            Assert.Equal(request.Answers.Single(answer => answer!.QuestionId == questions[index].Id)!.SelectedOptionId,
                feedback[index].GetProperty("selectedOptionId").GetInt32());
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("incomplete")]
    [InlineData("duplicate")]
    [InlineData("null")]
    [InlineData("unknown-question")]
    [InlineData("unknown-option")]
    [InlineData("other-question-option")]
    public async Task SubmitQuiz_InvalidAnswersReturnValidationProblem(string scenario)
    {
        var request = ValidRequest();
        switch (scenario)
        {
            case "missing": request.Answers = null; break;
            case "empty": request.Answers!.Clear(); break;
            case "incomplete": request.Answers!.RemoveAt(0); break;
            case "duplicate": request.Answers![1] = request.Answers[0]; break;
            case "null": request.Answers![0] = null; break;
            case "unknown-question": request.Answers![0]!.QuestionId = int.MaxValue; break;
            case "unknown-option": request.Answers![0]!.SelectedOptionId = int.MaxValue; break;
            case "other-question-option": request.Answers![0]!.SelectedOptionId = request.Answers[1]!.SelectedOptionId; break;
        }

        using var response = await _client.PostAsJsonAsync($"/api/learning/quizzes/{_quiz.Id}/submissions", request);
        await AssertValidationProblemAsync(response);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{broken")]
    [InlineData("{\"answers\":\"invalid\"}")]
    [InlineData("{\"answers\":[{\"questionId\":\"invalid\"}]}")]
    public async Task SubmitQuiz_InvalidJsonReturnsValidationProblem(string body)
    {
        using var response = await _client.PostAsync($"/api/learning/quizzes/{_quiz.Id}/submissions",
            new StringContent(body, Encoding.UTF8, "application/json"));
        await AssertValidationProblemAsync(response);
    }

    [Fact]
    public async Task SubmitQuiz_InvalidOptionReturnsReadableQuestionError()
    {
        var request = ValidRequest();
        var question = _quiz.Questions.Single(question => question.SortOrder == 2);
        request.Answers!.Single(answer => answer!.QuestionId == question.Id)!.SelectedOptionId = int.MaxValue;
        request.Answers!.Reverse();

        using var response = await _client.PostAsJsonAsync($"/api/learning/quizzes/{_quiz.Id}/submissions", request);
        await AssertValidationProblemAsync(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Please check your quiz answers.", json.RootElement.GetProperty("title").GetString());
        var error = Assert.Single(json.RootElement.GetProperty("errors").EnumerateObject());
        Assert.Equal("Question 2", error.Name);
        Assert.Equal($"The selected option is not available for \"{question.Text}\". Choose one of the options listed for this question.",
            error.Value[0].GetString());
    }

    [Fact]
    public async Task SubmitQuiz_RejectsClientSuppliedScore()
    {
        using var response = await _client.PostAsJsonAsync($"/api/learning/quizzes/{_quiz.Id}/submissions",
            new { answers = ValidRequest().Answers, correctAnswers = 5, score = 100 });
        await AssertValidationProblemAsync(response);
    }

    [Theory]
    [InlineData("unknown-quiz")]
    [InlineData("CRYPTO-BASICS")]
    public async Task GetQuiz_UnknownSlugReturns404(string slug)
    {
        using var response = await _client.GetAsync($"/api/learning/quizzes/{slug}");
        await AssertQuizNotFoundAsync(response);
    }

    [Fact]
    public async Task SubmitQuiz_UnknownQuizReturns404()
    {
        using var response = await _client.PostAsJsonAsync("/api/learning/quizzes/2147483647/submissions", ValidRequest());
        await AssertQuizNotFoundAsync(response);
    }

    [Fact]
    public async Task OpenApi_IncludesQuizReadAndSubmissionRoutes()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = json.RootElement.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/Learning/quizzes/{slug}").TryGetProperty("get", out _));
        Assert.True(paths.GetProperty("/api/Learning/quizzes/{quizId}/submissions").TryGetProperty("post", out _));
    }

    private SubmitQuizRequest ValidRequest() => new()
    {
        Answers = _quiz.Questions.Select(question => (SubmitQuizAnswerRequest?)new SubmitQuizAnswerRequest
        {
            QuestionId = question.Id, SelectedOptionId = question.Options.Single(option => option.IsCorrect).Id
        }).ToList()
    };

    private static async Task AssertValidationProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.NotEmpty(json.RootElement.GetProperty("errors").EnumerateObject());
        Assert.False(json.RootElement.TryGetProperty("data", out _));
    }

    private static async Task AssertQuizNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Quiz not found.", json.RootElement.GetProperty("title").GetString());
    }
}
