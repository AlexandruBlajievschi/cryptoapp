namespace backend.Features.Learning.Contracts;

public record ProgressDto(int[] CompletedLessonIds, int[] CompletedQuizIds);
