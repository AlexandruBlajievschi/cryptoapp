namespace backend.Infrastructure.ExternalApis.Stripe;

public sealed class StripeOptions
{
    public string FrontendOrigin { get; set; } = "http://localhost:5173";
    public string SecretKey { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    public string ProductId { get; set; } = "";
    public string PriceId { get; set; } = "";
}

public static class StripeOptionsRegistration
{
    public static void AddStripeOptions(this IServiceCollection services)
    {
        services.AddOptions<StripeOptions>()
            .BindConfiguration("Stripe")
            .Validate(o => Matches(o.WebhookSecret, "whsec_"),
                "Stripe:WebhookSecret requires a webhook signing secret (whsec_).")
            .Validate(o => Matches(o.SecretKey, "sk_test_"),
                "Stripe:SecretKey requires a sandbox secret key (sk_test_).")
            .Validate(o => Matches(o.ProductId, "prod_"),
                "Stripe:ProductId requires a product ID (prod_).")
            .Validate(o => Matches(o.PriceId, "price_"),
                "Stripe:PriceId requires a price ID (price_).")
            .Validate(o => Uri.TryCreate(o.FrontendOrigin, UriKind.Absolute, out var uri)
                && uri.GetLeftPart(UriPartial.Authority) == o.FrontendOrigin
                && uri.UserInfo.Length == 0 && (uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)),
                "Stripe:FrontendOrigin requires an HTTPS origin or local HTTP origin without a trailing slash.")
            .ValidateOnStart();
    }

    private static bool Matches(string? value, string prefix) =>
        value is not null && value.StartsWith(prefix, StringComparison.Ordinal)
        && value.Length > prefix.Length && !value.Any(char.IsWhiteSpace);
}
