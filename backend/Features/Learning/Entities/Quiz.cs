namespace backend.Features.Learning.Entities;

public class Quiz
{
    public int Id { get; set; }
    public required string Slug { get; set; }
    public required string Title { get; set; }
    public List<QuizQuestion> Questions { get; set; } = [];
}
