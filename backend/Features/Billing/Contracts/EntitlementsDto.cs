namespace backend.Features.Billing.Contracts;

public sealed record EntitlementsDto(DateTimeOffset? CurrentPeriodEndUtc, bool CancelAtPeriodEnd)
{
    public bool IsPremium => CurrentPeriodEndUtc.HasValue;
    public string Plan => IsPremium ? "Premium" : "Free";
}
