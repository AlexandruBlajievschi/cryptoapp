using System.Diagnostics;
using System.Text.Json;
using backend.Features.Billing;
using backend.Infrastructure.Caching;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Infrastructure.Logging;
using backend.Test.TestDoubles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Unit.Infrastructure.Logging;

public class FileLoggingTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("cryptoguide-");
    private string Logs => Path.Combine(_root.FullName, "logs");
    private readonly ConfigurationManager _config = new()
    {
        ["FileLogging:Enabled"] = "true",
        ["FileLogging:RetentionDays"] = "14",
        ["FileLogging:FileSizeLimitBytes"] = "10485760",
        ["FileLogging:RetainedFileCountLimit"] = "50"
    };

    private ILoggerFactory Start() =>
        LoggerFactory.Create(builder => builder.AddProviderFiles(_config, _root.FullName));

    private static void WriteHit(ILoggerFactory factory) =>
        factory.CreateLogger<ProviderCache>().LogInformation(new EventId(4004, "ProviderCache"),
            "ProviderCache Provider={Provider} Operation={Operation} CacheStatus={CacheStatus} TraceId={TraceId}",
            Provider.CoinMarketCap, "Quote", "Hit", Activity.Current?.TraceId);

    private string[] Files() => Directory.GetFiles(Logs, "cryptoguide-*.jsonl");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public async Task AsyncHostShutdownReleasesFile()
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProviderFiles(_config, _root.FullName));
        await using (var host = services.BuildServiceProvider())
            WriteHit(host.GetRequiredService<ILoggerFactory>());

        using var exclusive = File.Open(Assert.Single(Files()), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public void RestartAppendsStructuredEventsAndReleasesFile()
    {
        using var trace = new Activity("read").SetIdFormat(ActivityIdFormat.W3C).Start();
        using (var first = Start())
        {
            WriteHit(first);
            first.CreateLogger<CoinMarketCapClient>().LogInformation(new EventId(4001, "ProviderAttempt"),
                "Attempt={Attempt} StatusCode={StatusCode} DurationMs={DurationMs}", 1, 200, 1.25);
        }
        using (var second = Start())
        {
            second.CreateLogger<BillingService>().LogInformation(new EventId(4007, "SubscriptionSync"),
                "CurrentStatus={CurrentStatus} CancelAtPeriodEnd={CancelAtPeriodEnd}", "active", true);
        }

        var path = Assert.Single(Files());
        Assert.Matches(@"^cryptoguide-\d{8}\.jsonl$", Path.GetFileName(path));
        var lines = File.ReadAllLines(path).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        Assert.Equal(3, lines.Length);
        Assert.All(lines, line => Assert.Equal(trace.TraceId.ToString(), line.GetProperty("TraceId").GetString()));
        Assert.Equal(4004, lines[0].GetProperty("EventId").GetInt32());
        Assert.Equal("CoinMarketCap", lines[0].GetProperty("Provider").GetString());
        Assert.Equal("Hit", lines[0].GetProperty("CacheStatus").GetString());
        Assert.Equal(1, lines[1].GetProperty("Attempt").GetInt32());
        Assert.Equal(200, lines[1].GetProperty("StatusCode").GetInt32());
        Assert.Equal(1.25, lines[1].GetProperty("DurationMs").GetDouble());
        Assert.Equal("SubscriptionSync", lines[2].GetProperty("EventName").GetString());
        Assert.True(lines[2].GetProperty("CancelAtPeriodEnd").GetBoolean());
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public void OnlyApprovedEventsAndExplicitFieldsAreWritten()
    {
        using (var factory = Start())
        {
            var logger = factory.CreateLogger<BillingService>();
            using var scope = logger.BeginScope(new Dictionary<string, object?>
            {
                ["Customer"] = "private-customer",
                ["Operation"] = "private-scope"
            });
            logger.LogWarning(new EventId(4006, "BillingWebhook"), new Exception("private-exception"),
                "private-text Outcome={Outcome} Key={Key} EventType={EventType}", "Rejected", "private-key", "private-data");
            logger.LogWarning(new EventId(4006, "Other"), "private-name");
            logger.LogWarning(new EventId(4999, "BillingWebhook"), "private-id");
            factory.CreateLogger("Microsoft.EntityFrameworkCore").LogWarning(
                new EventId(4006, "BillingWebhook"), "private-sql");
            factory.CreateLogger("Authentication").LogWarning("private-token");
        }
        var line = Assert.Single(File.ReadAllLines(Assert.Single(Files())));
        Assert.DoesNotContain("private-", line);
        Assert.Equal("Rejected", JsonSerializer.Deserialize<JsonElement>(line).GetProperty("Outcome").GetString());
    }

    [Theory]
    [InlineData("Enabled", "false")]
    [InlineData("RetentionDays", "0")]
    [InlineData("RetainedFileCountLimit", "-1")]
    [InlineData("FileSizeLimitBytes", "invalid")]
    public void DisabledOrInvalidSettingsLeaveDiskUntouched(string key, string value)
    {
        _config["FileLogging:" + key] = value;
        using (var factory = Start()) WriteHit(factory);
        Assert.False(Directory.Exists(Logs));
    }

    [Fact]
    public void SizeRolloverRemovesOldestFilesAtCountLimit()
    {
        _config["FileLogging:FileSizeLimitBytes"] = "1";
        _config["FileLogging:RetainedFileCountLimit"] = "2";
        using (var factory = Start())
        {
            WriteHit(factory);
            WriteHit(factory);
            WriteHit(factory);
        }
        Assert.Equal(2, Files().Length);
        Assert.All(Files(), path => Assert.Single(File.ReadAllLines(path)));
        Assert.Contains(Files(), path => path.EndsWith("_002.jsonl", StringComparison.Ordinal));
    }

    [Fact]
    public void ExpiredMatchingFilesAreCleanedUpWhenOpeningToday()
    {
        Directory.CreateDirectory(Logs);
        var expired = Path.Combine(Logs, "cryptoguide-20010101.jsonl");
        var unrelated = Path.Combine(Logs, "other-20010101.jsonl");
        File.WriteAllText(expired, "");
        File.WriteAllText(unrelated, "");
        using (var factory = Start()) WriteHit(factory);
        Assert.False(File.Exists(expired));
        Assert.True(File.Exists(unrelated));
        Assert.Single(Files());
    }

    [Fact]
    public void UnavailableLogDirectoryDoesNotInterruptOtherProviders()
    {
        File.WriteAllText(Logs, "blocked");
        var other = new RecordingLogger<ProviderCache>();
        using var factory = LoggerFactory.Create(builder =>
        {
            builder.AddProviderFiles(_config, _root.FullName);
            builder.AddProvider(new RecordingProvider(other));
        });
        WriteHit(factory);
        Assert.Single(other.Events);
        Assert.Equal("blocked", File.ReadAllText(Logs));
    }

    private sealed class RecordingProvider(ILogger logger) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => logger;
        public void Dispose() { }
    }
}
