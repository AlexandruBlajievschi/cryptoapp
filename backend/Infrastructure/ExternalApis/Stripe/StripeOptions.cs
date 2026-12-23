namespace backend.Infrastructure.ExternalApis.Stripe;

public sealed class StripeOptions
{
    public string SecretKey { get; set; } = "";
    public string ProductId { get; set; } = "";
    public string PriceId { get; set; } = "";
}

public static class StripeOptionsRegistration
{
    public static void AddStripeOptions(this IServiceCollection services)
    {
        services.AddOptions<StripeOptions>()
            .BindConfiguration("Stripe")
            .Validate(o => Matches(o.SecretKey, "sk_test_"),
                "Stripe:SecretKey requires a sandbox secret key (sk_test_).")
            .Validate(o => Matches(o.ProductId, "prod_"),
                "Stripe:ProductId requires a product ID (prod_).")
            .Validate(o => Matches(o.PriceId, "price_"),
                "Stripe:PriceId requires a price ID (price_).")
            .ValidateOnStart();
    }

    private static bool Matches(string? value, string prefix) =>
        value is not null && value.StartsWith(prefix, StringComparison.Ordinal)
        && value.Length > prefix.Length && !value.Any(char.IsWhiteSpace);
}
