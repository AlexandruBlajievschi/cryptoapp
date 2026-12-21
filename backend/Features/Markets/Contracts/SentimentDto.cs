namespace backend.Features.Markets.Contracts;

public record SentimentDto(bool IsAvailable, int? Score, string? Classification, DateTimeOffset? Timestamp)
{
    public static SentimentDto Unavailable { get; } = new(false, null, null, null);
}
