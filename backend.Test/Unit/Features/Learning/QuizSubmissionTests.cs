using backend.Features.Learning.Entities;
using backend.Features.Learning.SubmitQuiz;

namespace backend.Test.Unit.Features.Learning;

public class QuizSubmissionTests
{
    [Theory]
    [InlineData(true, true, 2)]
    [InlineData(true, false, 1)]
    [InlineData(false, false, 0)]
    public void Grade_UsesAnswerKeyAndReturnsOrderedEducationalFeedback(bool firstCorrect, bool secondCorrect, int score)
    {
        var quiz = CreateQuiz();
        var request = new SubmitQuizRequest
        {
            Answers =
            [
                new() { QuestionId = 20, SelectedOptionId = secondCorrect ? 201 : 202 },
                new() { QuestionId = 10, SelectedOptionId = firstCorrect ? 101 : 102 }
            ]
        };

        var result = QuizGrader.Grade(quiz, request);

        Assert.Equal(7, result.QuizId);
        Assert.Equal(score, result.CorrectAnswers);
        Assert.Equal(2, result.TotalQuestions);
        Assert.Equal(new[] { 10, 20 }, result.Answers.Select(answer => answer.QuestionId));
        Assert.Equal(new[] { 101, 201 }, result.Answers.Select(answer => answer.CorrectOptionId));
        Assert.Equal(new[] { "First explanation", "Second explanation" }, result.Answers.Select(answer => answer.Explanation));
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
    [InlineData("extra")]
    public void Validate_RejectsInvalidAnswers(string scenario)
    {
        var quiz = CreateQuiz();
        var request = new SubmitQuizRequest
        {
            Answers = [new() { QuestionId = 10, SelectedOptionId = 101 }, new() { QuestionId = 20, SelectedOptionId = 201 }]
        };
        switch (scenario)
        {
            case "missing": request.Answers = null; break;
            case "empty": request.Answers.Clear(); break;
            case "incomplete": request.Answers.RemoveAt(1); break;
            case "duplicate": request.Answers[1]!.QuestionId = 10; break;
            case "null": request.Answers[0] = null; break;
            case "unknown-question": request.Answers[0]!.QuestionId = 999; break;
            case "unknown-option": request.Answers[0]!.SelectedOptionId = 999; break;
            case "other-question-option": request.Answers[0]!.SelectedOptionId = 201; break;
            case "extra": request.Answers.Add(new() { QuestionId = 30, SelectedOptionId = 301 }); break;
        }

        Assert.False(new SubmitQuizRequestValidator(quiz).Validate(request).IsValid);
    }

    [Fact]
    public void Validate_InvalidOptionIdentifiesQuestionRegardlessOfSubmissionOrder()
    {
        var request = new SubmitQuizRequest
        {
            Answers = [new() { QuestionId = 20, SelectedOptionId = 101 }, new() { QuestionId = 10, SelectedOptionId = 101 }]
        };

        var error = Assert.Single(new SubmitQuizRequestValidator(CreateQuiz()).Validate(request).Errors);

        Assert.Equal("Question 2", error.PropertyName);
        Assert.Equal("The selected option is not available for \"Second question\". Choose one of the options listed for this question.", error.ErrorMessage);
    }

    [Fact]
    public void Validate_MissingAnswerIdentifiesTheUnansweredQuestion()
    {
        var request = new SubmitQuizRequest
        {
            Answers = [new() { QuestionId = 10, SelectedOptionId = 101 }]
        };

        var errors = new SubmitQuizRequestValidator(CreateQuiz()).Validate(request).Errors;

        Assert.Contains(errors, error => error.PropertyName == "Question 2"
            && error.ErrorMessage == "No answer was submitted for \"Second question\". Choose one of the options listed for this question.");
    }

    [Fact]
    public void Validate_AcceptsIncorrectAnswersInAnyOrder()
    {
        var request = new SubmitQuizRequest
        {
            Answers = [new() { QuestionId = 20, SelectedOptionId = 202 }, new() { QuestionId = 10, SelectedOptionId = 102 }]
        };

        Assert.True(new SubmitQuizRequestValidator(CreateQuiz()).Validate(request).IsValid);
    }

    private static Quiz CreateQuiz() => new()
    {
        Id = 7, Slug = "basics", Title = "Basics",
        Questions =
        [
            new()
            {
                Id = 20, Text = "Second question", Explanation = "Second explanation", SortOrder = 2,
                Options = [new() { Id = 201, Text = "Correct", IsCorrect = true }, new() { Id = 202, Text = "Incorrect" }]
            },
            new()
            {
                Id = 10, Text = "First question", Explanation = "First explanation", SortOrder = 1,
                Options = [new() { Id = 101, Text = "Correct", IsCorrect = true }, new() { Id = 102, Text = "Incorrect" }]
            }
        ]
    };
}
