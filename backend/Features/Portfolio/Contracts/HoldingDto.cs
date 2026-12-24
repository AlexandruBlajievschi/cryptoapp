using System.Text.Json.Serialization;

namespace backend.Features.Portfolio.Contracts;

public record HoldingDto(int CmcCoinId, string? Name, string? Symbol, decimal Quantity,
    decimal AverageBuyPriceUsd, decimal? CurrentPriceUsd, DateTimeOffset? QuoteTimestampUtc)
{
    public bool IsQuoteAvailable => CurrentPriceUsd.HasValue;
    public decimal? CurrentValueUsd => Quantity * CurrentPriceUsd;
    public decimal? UnrealizedPnlPercent => (CurrentPriceUsd - AverageBuyPriceUsd) / AverageBuyPriceUsd * 100m;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CostBasisUsd { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? UnrealizedPnlUsd { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? AllocationPercent { get; init; }
}
