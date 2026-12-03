namespace backend.Features.Learning.Contracts;

public class LessonDto
{
    public int Id { get; set; }
    public required string Slug { get; set; }
    public required string Title { get; set; }
    public required int SortOrder { get; set; }
    public required string Content { get; set; }
}
