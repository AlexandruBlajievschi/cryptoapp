using backend.Features.Portfolio.Entities;

namespace backend.Features.Portfolio;

public record OpenPosition(int CmcCoinId, decimal Quantity, decimal AverageBuyPriceUsd,
    string? CoinName = null, string? CoinSymbol = null);

public static class PortfolioCalculator
{
    public static IEnumerable<OpenPosition> OpenPositions(IEnumerable<VirtualTransaction> trades)
    {
        foreach (var coin in trades.GroupBy(t => t.CmcCoinId).OrderBy(g => g.Key))
        {
            decimal quantity = 0, average = 0;
            string? name = null, symbol = null;
            foreach (var trade in coin.OrderBy(t => t.OccurredAtUtc).ThenBy(t => t.Id))
            {
                name = trade.CoinName ?? name;
                symbol = trade.CoinSymbol ?? symbol;
                if (trade.Side == TransactionSide.SELL)
                {
                    quantity -= trade.Quantity;
                    continue;
                }

                var next = quantity + trade.Quantity;
                // Scale tiny quantities before multiplication to preserve fractional costs.
                var scale = next < 1m ? 10_000_000_000_000_000m : 1m;
                average = quantity == 0 ? trade.UnitPriceUsd :
                    (quantity * scale * average + trade.Quantity * scale * trade.UnitPriceUsd) / (next * scale);
                quantity = next;
            }

            if (quantity > 0) yield return new OpenPosition(coin.Key, quantity, average, name, symbol);
        }
    }
}
