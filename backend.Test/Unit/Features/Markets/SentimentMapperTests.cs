using backend.Features.Markets.Mapping;
using backend.Infrastructure.ExternalApis.AlternativeMe.Models;

namespace backend.Test.Unit.Features.Markets;

public class SentimentMapperTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void ToDto_MapsScoreLabelAndUtcTimestamp(int score)
    {
        var entry = new FearAndGreedEntry
        {
            Value = score,
            Classification = " Extreme Fear ",
            Timestamp = 1704067200
        };

        var sentiment = SentimentMapper.ToDto(entry);

        Assert.NotNull(sentiment);
        Assert.True(sentiment.IsAvailable);
        Assert.Equal(score, sentiment.Score);
        Assert.Equal("Extreme Fear", sentiment.Classification);
        Assert.Equal(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), sentiment.Timestamp);
    }

    [Theory]
    [InlineData(null, "Fear", 1704067200L)]
    [InlineData(-1, "Fear", 1704067200L)]
    [InlineData(101, "Greed", 1704067200L)]
    [InlineData(32, null, 1704067200L)]
    [InlineData(32, " ", 1704067200L)]
    [InlineData(32, "Fear", null)]
    [InlineData(32, "Fear", 0L)]
    [InlineData(32, "Fear", 253402300800L)]
    public void ToDto_RejectsMissingOrInvalidFields(int? score, string? classification, long? timestamp)
    {
        var entry = new FearAndGreedEntry
        {
            Value = score,
            Classification = classification,
            Timestamp = timestamp
        };

        Assert.Null(SentimentMapper.ToDto(entry));
    }
}
