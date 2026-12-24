using System.Text.Json.Serialization;

namespace backend.Features.Portfolio.Contracts;

public record PortfolioDto(IReadOnlyList<HoldingDto> Holdings)
{
    public string QuoteCurrency => "USD";
    public bool IsValuationComplete => Holdings.All(h => h.IsQuoteAvailable);
    public decimal? TotalValueUsd => IsValuationComplete ? Holdings.Sum(h => h.CurrentValueUsd) : null;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? TotalCostBasisUsd { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? TotalUnrealizedPnlUsd { get; init; }
}
