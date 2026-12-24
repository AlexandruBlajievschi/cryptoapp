using backend.Features.Portfolio;
using backend.Features.Portfolio.Contracts;
using backend.Features.Portfolio.Entities;
using backend.Features.Portfolio.Export;

namespace backend.Test.Unit.Features.Portfolio;

public class PremiumAnalyticsTests
{
    private static HoldingDto Holding(decimal? price) => new(1, null, null, 2, 5, price, null);

    [Fact]
    public void AllocationUsesMarketValueAndProfitUsesRemainingBasis()
    {
        var result = PortfolioAnalyticsCalculator.Enrich(new PortfolioDto([Holding(9), Holding(3)]));
        Assert.Equal(20m, result.TotalCostBasisUsd);
        Assert.Equal(4m, result.TotalUnrealizedPnlUsd);
        Assert.Equal(75m, result.Holdings[0].AllocationPercent);
        Assert.Equal(-4m, result.Holdings[1].UnrealizedPnlUsd);
    }

    [Fact]
    public void MissingQuotesPreserveBasisButPreventAllocationAndTotalProfit()
    {
        var result = PortfolioAnalyticsCalculator.Enrich(new PortfolioDto([Holding(null), Holding(4)]));
        Assert.Equal(20m, result.TotalCostBasisUsd);
        Assert.Null(result.TotalUnrealizedPnlUsd);
        Assert.All(result.Holdings, h => Assert.Null(h.AllocationPercent));
        Assert.Null(PortfolioAnalyticsCalculator.Enrich(new PortfolioDto([Holding(0)])).Holdings[0].AllocationPercent);
        Assert.Equal(0m, PortfolioAnalyticsCalculator.Enrich(new PortfolioDto([])).TotalUnrealizedPnlUsd);
    }

    [Fact]
    public void CsvQuotesSymbolsAndNeutralizesFormulaPrefixes()
    {
        var row = PortfolioCsvExporter.Row(new VirtualTransaction
        {
            OccurredAtUtc = DateTime.UnixEpoch, CmcCoinId = 1, CoinSymbol = "=a,\"b", Quantity = 1.5m, UnitPriceUsd = 2, Side = TransactionSide.BUY
        });
        Assert.Contains("\"'=a,\"\"b\",BUY,1.5,2,3.0", row);
    }
}
