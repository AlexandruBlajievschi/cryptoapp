namespace backend.Features.Portfolio.Entities;

public enum TransactionSide
{
    BUY = 1,
    SELL = 2
}

public class VirtualTransaction
{
    public int Id { get; set; }
    public int PortfolioId { get; set; }
    public required int CmcCoinId { get; set; }
    public required TransactionSide Side { get; set; }
    public required decimal Quantity { get; set; }
    public required decimal UnitPriceUsd { get; set; }
    public required DateTime OccurredAtUtc { get; set; }
}
