using backend.Infrastructure.ExternalApis.Stripe;
using backend.Test.TestDoubles;
using Microsoft.Extensions.Options;

namespace backend.Test.Unit.Infrastructure;

public class StripeWebhookVerifierTests
{
    private readonly StripeWebhookVerifier _verifier = new(Options.Create(new StripeOptions
    {
        WebhookSecret = "whsec_fake"
    }));

    [Fact]
    public void RequiresFreshSignatureOnOriginalPayload()
    {
        var body = StripeWebhook.Body("customer.subscription.created", new { id = "sub_1" });
        Assert.Throws<InvalidWebhookException>(() => _verifier.Verify(body, StripeWebhook.Sign(body, 600)));
        Assert.Throws<InvalidWebhookException>(() => _verifier.Verify(body + " ", StripeWebhook.Sign(body)));
        Assert.Throws<InvalidWebhookException>(() => _verifier.Verify(body, "t=invalid,v1=invalid"));
        Assert.Throws<InvalidWebhookException>(() => _verifier.Verify("{", StripeWebhook.Sign("{")));
    }

    [Fact]
    public void SkipsUnrelatedPaymentsAndReadsLegacyInvoiceReference()
    {
        var invoice = StripeWebhook.Body("invoice.paid", new { subscription = "sub_1" });
        Assert.Equal("sub_1", _verifier.Verify(invoice, StripeWebhook.Sign(invoice))?.SubscriptionId);
        var standalone = StripeWebhook.Body("invoice.paid", new { id = "in_1" });
        Assert.Null(_verifier.Verify(standalone, StripeWebhook.Sign(standalone)));
        var payment = StripeWebhook.Body("checkout.session.completed", new { mode = "payment" });
        Assert.Null(_verifier.Verify(payment, StripeWebhook.Sign(payment)));
    }
}
