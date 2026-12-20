namespace backend.Features.Learning.Entities;

public class UserLessonProgress
{
    public required string UserId { get; set; }
    public int LessonId { get; set; }
    public DateTime CompletedAtUtc { get; set; }
}
