using backend.Features.Learning.Contracts;
using backend.Features.Learning.Entities;

namespace backend.Features.Learning.SubmitQuiz;

public static class QuizGrader
{
    // Call only after validating the submission against this quiz.
    public static QuizSubmissionResultDto Grade(Quiz quiz, SubmitQuizRequest request)
    {
        var answersByQuestion = request.Answers!.ToDictionary(answer => answer!.QuestionId, answer => answer!);
        var feedback = quiz.Questions.OrderBy(question => question.SortOrder).ThenBy(question => question.Id)
            .Select(question =>
            {
                var selectedOptionId = answersByQuestion[question.Id].SelectedOptionId;
                var correctOptionId = question.Options.Single(option => option.IsCorrect).Id;
                return new QuizAnswerFeedbackDto
                {
                    QuestionId = question.Id,
                    SelectedOptionId = selectedOptionId,
                    CorrectOptionId = correctOptionId,
                    IsCorrect = selectedOptionId == correctOptionId,
                    Explanation = question.Explanation
                };
            }).ToArray();

        return new QuizSubmissionResultDto
        {
            QuizId = quiz.Id,
            CorrectAnswers = feedback.Count(answer => answer.IsCorrect),
            TotalQuestions = feedback.Length,
            Answers = feedback
        };
    }
}
