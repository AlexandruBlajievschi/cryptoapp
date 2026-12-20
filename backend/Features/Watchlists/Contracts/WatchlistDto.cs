namespace backend.Features.Watchlists.Contracts;

public record WatchlistDto(int Id, string Name, bool IsDefault, int[] CoinIds, int CoinLimit);
