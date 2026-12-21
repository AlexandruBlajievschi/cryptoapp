using backend.Features.Markets.Contracts;
using backend.Infrastructure.ExternalApis.AlternativeMe.Models;

namespace backend.Features.Markets.Mapping;

public static class SentimentMapper
{
    public static SentimentDto? ToDto(FearAndGreedEntry entry)
    {
        if (entry.Value is null or < 0 or > 100 ||
            string.IsNullOrWhiteSpace(entry.Classification) ||
            entry.Timestamp is null or <= 0 ||
            entry.Timestamp > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return null;
        }

        var timestamp = DateTimeOffset.FromUnixTimeSeconds(entry.Timestamp.Value);
        return new SentimentDto(true, entry.Value, entry.Classification.Trim(), timestamp);
    }
}
