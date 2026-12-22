using backend.Features.Portfolio;
using backend.Features.Portfolio.Contracts;
using backend.Features.Portfolio.Entities;

namespace backend.Test.Unit.Features.Portfolio;

public class PortfolioCalculatorTests
{
    private static VirtualTransaction Buy(int id, decimal quantity, decimal price, int minute = 0) => new()
    {
        Id = id, CmcCoinId = 1, Quantity = quantity, UnitPriceUsd = price,
        Side = TransactionSide.BUY, OccurredAtUtc = DateTime.UnixEpoch.AddMinutes(minute)
    };

    private static VirtualTransaction Sell(int id, decimal quantity)
    {
        var trade = Buy(id, quantity, 100);
        trade.Side = TransactionSide.SELL;
        return trade;
    }

    [Fact]
    public void PartialSaleKeepsAverageAndNextBuyWeightsRemainingQuantity()
    {
        var trades = new[] { Buy(1, 0.5m, 80000), Buy(2, 0.3m, 100000), Sell(3, 0.2m) };
        Assert.Equal(new OpenPosition(1, 0.6m, 87500), Assert.Single(PortfolioCalculator.OpenPositions(trades)));
        var increased = PortfolioCalculator.OpenPositions(trades.Append(Buy(4, 0.4m, 100000)));
        Assert.Equal(new OpenPosition(1, 1, 92500), Assert.Single(increased));
    }

    [Fact]
    public void ReopeningResetsCostInTimestampThenIdOrder()
    {
        var trades = new[] { Buy(1, 3, 25, 1), Sell(3, 2), Buy(2, 2, 50) };
        Assert.Equal(new OpenPosition(1, 3, 25), Assert.Single(PortfolioCalculator.OpenPositions(trades)));
        Assert.Empty(PortfolioCalculator.OpenPositions(trades.Skip(1)));
    }

    [Fact]
    public void TinyTradesPreserveWeightedPrice()
    {
        const decimal tiny = 0.0000000000000001m;
        var positions = PortfolioCalculator.OpenPositions([Buy(1, tiny, tiny), Buy(2, tiny, tiny * 3)]);
        Assert.Equal(new OpenPosition(1, tiny * 2, tiny * 2), Assert.Single(positions));
    }

    [Theory]
    [InlineData(105, 20)]
    [InlineData(70, -20)]
    [InlineData(87.5, 0)]
    public void PercentageUsesAverageOfOpenPosition(decimal price, decimal expected)
    {
        var holding = new HoldingDto(1, "Bitcoin", "BTC", 0.6m, 87.5m, price, DateTimeOffset.UnixEpoch);
        Assert.Equal(expected, holding.UnrealizedPnlPercent);
        Assert.Equal(0.6m * price, holding.CurrentValueUsd);
    }
}
