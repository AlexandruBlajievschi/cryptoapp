namespace backend.Features.Portfolio.Contracts;

public record TransactionDto(int Id, int CmcCoinId, string Side, decimal Quantity,
    decimal UnitPriceUsd, DateTime OccurredAtUtc)
{
    public decimal TotalUsd => Quantity * UnitPriceUsd;
}
