using System.Text.Json.Serialization;

namespace backend.Features.Watchlists.AddCoin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record AddCoinRequest(int CmcCoinId);
