namespace backend.Features.Learning.Entities;

public class QuizAnswerOption
{
    public int Id { get; set; }
    public int QuizQuestionId { get; set; }
    public required string Text { get; set; }
    public int SortOrder { get; set; }
    public bool IsCorrect { get; set; }
}
