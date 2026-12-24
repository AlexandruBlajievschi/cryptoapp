using backend.Features.Portfolio.Contracts;

namespace backend.Features.Portfolio;

public static class PortfolioAnalyticsCalculator
{
    public static PortfolioDto Enrich(PortfolioDto portfolio)
    {
        var total = portfolio.TotalValueUsd;
        var holdings = portfolio.Holdings.Select(h =>
        {
            var cost = h.Quantity * h.AverageBuyPriceUsd;
            return h with
            {
                CostBasisUsd = cost,
                UnrealizedPnlUsd = h.CurrentValueUsd - cost,
                AllocationPercent = total > 0 ? h.CurrentValueUsd / total * 100m : null
            };
        }).ToArray();
        var basis = holdings.Sum(h => h.CostBasisUsd);
        return new PortfolioDto(holdings)
        {
            TotalCostBasisUsd = basis,
            TotalUnrealizedPnlUsd = total - basis
        };
    }
}
