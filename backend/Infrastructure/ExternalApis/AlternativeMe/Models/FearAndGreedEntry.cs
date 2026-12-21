using System.Text.Json.Serialization;

namespace backend.Infrastructure.ExternalApis.AlternativeMe.Models;

public class FearAndGreedEntry
{
    public int? Value { get; set; }

    [JsonPropertyName("value_classification")]
    public string? Classification { get; set; }

    public long? Timestamp { get; set; }
}
