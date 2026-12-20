namespace backend.Features.Learning.Entities;

public class UserQuizProgress
{
    public required string UserId { get; set; }
    public int QuizId { get; set; }
    public DateTime CompletedAtUtc { get; set; }
}
