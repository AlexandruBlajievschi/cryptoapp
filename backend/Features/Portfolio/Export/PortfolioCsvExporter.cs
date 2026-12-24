using backend.Features.Portfolio.Entities;

namespace backend.Features.Portfolio.Export;

public static class PortfolioCsvExporter
{
    public const string Header = "TransactionId,OccurredAtUtc,CoinId,Symbol,Side,Quantity,UnitPriceUsd,TotalUsd";

    public static string Row(VirtualTransaction trade)
    {
        var symbol = trade.CoinSymbol ?? "";
        if (symbol.TrimStart() is [ '=' or '+' or '-' or '@', .. ] || symbol is [ '\t' or '\r' or '\n', .. ])
            symbol = "'" + symbol;
        symbol = symbol.Replace("\"", "\"\"");
        return FormattableString.Invariant(
            $"{trade.Id},{trade.OccurredAtUtc:O},{trade.CmcCoinId},\"{symbol}\",{trade.Side},{trade.Quantity},{trade.UnitPriceUsd},{trade.Quantity * trade.UnitPriceUsd}");
    }
}
