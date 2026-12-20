namespace backend.Features.Watchlists.Entities;

public class Watchlist
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public required string Name { get; set; }
    public bool IsDefault { get; set; }
    public List<WatchlistItem> Items { get; set; } = [];

    public static Watchlist CreateDefault(string userId) => new()
    {
        UserId = userId,
        Name = "My Watchlist",
        IsDefault = true
    };
}
