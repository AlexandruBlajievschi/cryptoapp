namespace backend.Features.Portfolio.Contracts;

public record TransactionDto(int Id, int CmcCoinId, string Side, decimal Quantity,
    decimal UnitPriceUsd, DateTime OccurredAtUtc, string? CoinName, string? CoinSymbol)
{
    public decimal TotalUsd => Quantity * UnitPriceUsd;
}
