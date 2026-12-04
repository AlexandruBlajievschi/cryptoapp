namespace backend.Features.Learning.Contracts;

public class QuizAnswerFeedbackDto
{
    public int QuestionId { get; set; }
    public int SelectedOptionId { get; set; }
    public int CorrectOptionId { get; set; }
    public bool IsCorrect { get; set; }
    public required string Explanation { get; set; }
}
