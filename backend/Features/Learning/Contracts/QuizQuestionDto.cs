namespace backend.Features.Learning.Contracts;

public class QuizQuestionDto
{
    public int Id { get; set; }
    public required string Text { get; set; }
    public required int SortOrder { get; set; }
    public required IReadOnlyList<QuizAnswerOptionDto> Options { get; set; }
}
