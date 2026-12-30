using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace backend.Test.TestDoubles;

internal static class StripeWebhook
{
    public static async Task<HttpStatusCode> Post(HttpClient client, string body, string? signature = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        if (signature != "") request.Headers.Add("Stripe-Signature", signature ?? Sign(body));
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    public static string Body(string type, object resource, string? id = null, bool live = false) =>
        JsonSerializer.Serialize(new
        {
            id = id ?? $"evt_{Guid.NewGuid():N}", type, livemode = live, data = new { @object = resource }
        });

    public static string Sign(string body, int ageSeconds = 0)
    {
        var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ageSeconds;
        var signature = HMACSHA256.HashData("whsec_fake"u8, Encoding.UTF8.GetBytes($"{time}.{body}"));
        return $"t={time},v1={Convert.ToHexStringLower(signature)}";
    }
}
