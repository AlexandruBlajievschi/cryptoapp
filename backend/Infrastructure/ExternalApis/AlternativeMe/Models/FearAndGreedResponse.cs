namespace backend.Infrastructure.ExternalApis.AlternativeMe.Models;

public class FearAndGreedResponse
{
    public required List<FearAndGreedEntry> Data { get; set; }
    public ResponseMetadata? Metadata { get; set; }
}
