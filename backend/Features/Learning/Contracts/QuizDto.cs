namespace backend.Features.Learning.Contracts;

public class QuizDto
{
    public int Id { get; set; }
    public required string Slug { get; set; }
    public required string Title { get; set; }
    public required IReadOnlyList<QuizQuestionDto> Questions { get; set; }
}
