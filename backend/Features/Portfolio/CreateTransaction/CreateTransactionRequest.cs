using System.Text.Json.Serialization;

namespace backend.Features.Portfolio.CreateTransaction;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record CreateTransactionRequest(int CmcCoinId, string? Side, decimal Quantity);
