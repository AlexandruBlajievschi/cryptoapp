namespace backend.Features.Learning.Entities;

public class QuizQuestion
{
    public int Id { get; set; }
    public int QuizId { get; set; }
    public required string Text { get; set; }
    public required string Explanation { get; set; }
    public int SortOrder { get; set; }
    public List<QuizAnswerOption> Options { get; set; } = [];
}
