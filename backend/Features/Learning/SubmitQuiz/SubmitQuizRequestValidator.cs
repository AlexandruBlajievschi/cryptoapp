using backend.Features.Learning.Entities;
using FluentValidation;

namespace backend.Features.Learning.SubmitQuiz;

public class SubmitQuizRequestValidator : AbstractValidator<SubmitQuizRequest>
{
    public SubmitQuizRequestValidator(Quiz quiz)
    {
        RuleFor(request => request.Answers).Custom((answers, context) =>
        {
            if (answers is null || answers.Count == 0)
            {
                context.AddFailure("Quiz", "Choose one option for every question before submitting the quiz.");
                return;
            }

            if (answers.Count != quiz.Questions.Count)
            {
                context.AddFailure("Quiz", "Submit exactly one answer for each question in this quiz.");
            }

            var questionsById = quiz.Questions.ToDictionary(question => question.Id);
            var answeredQuestions = new HashSet<int>();
            for (var index = 0; index < answers.Count; index++)
            {
                var answer = answers[index];
                if (answer is null)
                {
                    context.AddFailure("Quiz", "An answer is empty. Choose one option for every question.");
                    continue;
                }

                if (!questionsById.TryGetValue(answer.QuestionId, out var question))
                {
                    context.AddFailure("Quiz", $"Question ID {answer.QuestionId} is not part of this quiz. Answer only the questions listed in this quiz.");
                    continue;
                }

                var questionLabel = $"Question {question.SortOrder}";
                if (!answeredQuestions.Add(answer.QuestionId))
                {
                    context.AddFailure(questionLabel, $"More than one answer was submitted for \"{question.Text}\". Choose only one option for this question.");
                }

                if (!question.Options.Any(option => option.Id == answer.SelectedOptionId))
                {
                    context.AddFailure(questionLabel, $"The selected option is not available for \"{question.Text}\". Choose one of the options listed for this question.");
                }
            }

            foreach (var question in quiz.Questions.OrderBy(question => question.SortOrder))
            {
                if (!answeredQuestions.Contains(question.Id))
                {
                    context.AddFailure($"Question {question.SortOrder}", $"No answer was submitted for \"{question.Text}\". Choose one of the options listed for this question.");
                }
            }
        });
    }
}
