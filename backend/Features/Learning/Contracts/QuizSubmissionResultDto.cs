namespace backend.Features.Learning.Contracts;

public class QuizSubmissionResultDto
{
    public int QuizId { get; set; }
    public int CorrectAnswers { get; set; }
    public int TotalQuestions { get; set; }
    public required IReadOnlyList<QuizAnswerFeedbackDto> Answers { get; set; }
}
