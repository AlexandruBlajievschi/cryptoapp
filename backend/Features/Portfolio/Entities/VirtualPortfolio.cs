namespace backend.Features.Portfolio.Entities;

public class VirtualPortfolio
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public string QuoteCurrency { get; set; } = "USD";
    public List<VirtualTransaction> Transactions { get; set; } = [];
}
