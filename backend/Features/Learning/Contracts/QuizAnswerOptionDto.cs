namespace backend.Features.Learning.Contracts;

public class QuizAnswerOptionDto
{
    public int Id { get; set; }
    public required string Text { get; set; }
    public required int SortOrder { get; set; }
}
