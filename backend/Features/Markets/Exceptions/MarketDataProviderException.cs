namespace backend.Features.Markets.Exceptions;

public class MarketDataProviderException : Exception
{
    public bool IsTransient { get; init; }

    public MarketDataProviderException(string message) : base(message)
    {
    }

    public MarketDataProviderException(string message, Exception innerException) : base(message, innerException)
    {

    }

}
