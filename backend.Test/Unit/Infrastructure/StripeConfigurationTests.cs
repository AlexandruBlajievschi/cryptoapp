using backend.Infrastructure.Configuration;
using backend.Infrastructure.ExternalApis.Stripe;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace backend.Test.Unit.Infrastructure;

public class StripeConfigurationTests
{
    [Fact]
    public async Task LocalFile_BindsSandboxSettingsAndPreservesOverrides()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, ".env"),
                "Stripe__WebhookSecret=whsec_fake\n" +
                "Stripe__SecretKey=sk_test_fake\nStripe__ProductId=prod_demo\n" +
                "Stripe__PriceId=price_file\nUnrelated__Value=ignored\n");
            var builder = CreateBuilder();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Stripe:PriceId"] = "price_override"
            });
            LocalEnvironmentConfiguration.LoadLocalEnv(builder.Configuration, root.FullName);
            Assert.Null(builder.Configuration["Unrelated:Value"]);
            using var host = builder.Build();
            await host.StartAsync();
            var options = host.Services.GetRequiredService<IOptions<StripeOptions>>().Value;
            Assert.Equal("sk_test_fake", options.SecretKey);
            Assert.Equal("prod_demo", options.ProductId);
            Assert.Equal("price_override", options.PriceId);
            await host.StopAsync();
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task UnconfiguredStripe_StopsStartupAndReportsAllRequiredFields(string? empty)
    {
        var builder = CreateBuilder();
        if (empty != null)
        {
            builder.Configuration["Stripe:SecretKey"] = empty;
            builder.Configuration["Stripe:ProductId"] = empty;
            builder.Configuration["Stripe:PriceId"] = empty;
        }
        using var host = builder.Build();
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
        Assert.Contains("Stripe:SecretKey", error.Message);
        Assert.Contains("Stripe:ProductId", error.Message);
        Assert.Contains("Stripe:PriceId", error.Message);
        Assert.Contains("Stripe:WebhookSecret", error.Message);
    }

    [Theory]
    [InlineData("WebhookSecret", "sk_test_wrong")]
    [InlineData("WebhookSecret", "")]
    [InlineData("SecretKey", "sk_live_fake")]
    [InlineData("SecretKey", "pk_test_fake")]
    [InlineData("SecretKey", "sk_test_")]
    [InlineData("SecretKey", "sk_test_bad key")]
    [InlineData("FrontendOrigin", "http://example.test")]
    [InlineData("FrontendOrigin", "https://example.test/path")]
    [InlineData("ProductId", "price_wrong")]
    [InlineData("PriceId", "prod_wrong")]
    [InlineData("SecretKey", "")]
    [InlineData("ProductId", "")]
    [InlineData("PriceId", "")]
    public async Task InvalidSettings_StopStartupWithoutDisclosingValues(string field, string invalid)
    {
        var builder = CreateBuilder();
        builder.Configuration["Stripe:SecretKey"] = "sk_test_fake";
        builder.Configuration["Stripe:ProductId"] = "prod_demo";
        builder.Configuration["Stripe:PriceId"] = "price_demo";
        builder.Configuration["Stripe:WebhookSecret"] = "whsec_fake";
        builder.Configuration[$"Stripe:{field}"] = invalid;
        using var host = builder.Build();
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
        Assert.Contains($"Stripe:{field}", error.Message);
        Assert.DoesNotContain("fake", error.Message);
        Assert.DoesNotContain("wrong", error.Message);
    }

    private static HostApplicationBuilder CreateBuilder()
    {
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Services.AddStripeOptions();
        return builder;
    }
}
