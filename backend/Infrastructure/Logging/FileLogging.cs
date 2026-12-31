using Microsoft.Extensions.Logging.Abstractions;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace backend.Infrastructure.Logging;

public static class FileLogging
{
    public static void AddProviderFiles(this ILoggingBuilder logging, IConfiguration configuration, string contentRoot)
    {
        // Resolve settings after host overrides. DI owns the provider and flushes it on shutdown.
        logging.Services.AddSingleton<ILoggerProvider>(_ =>
            CreateProvider(configuration.GetSection("FileLogging"), contentRoot));
    }

    private static ILoggerProvider CreateProvider(IConfiguration settings, string contentRoot)
    {
        if (!bool.TryParse(settings["Enabled"], out var enabled) || !enabled)
            return NullLoggerProvider.Instance;

        if (!int.TryParse(settings["RetentionDays"], out var days) || days is < 1 or > 3650 ||
            !long.TryParse(settings["FileSizeLimitBytes"], out var size) || size <= 0 ||
            !int.TryParse(settings["RetainedFileCountLimit"], out var count) || count <= 0)
        {
            Console.Error.WriteLine("Invalid FileLogging limits. Provider file logging disabled.");
            return NullLoggerProvider.Instance;
        }

        var path = Path.Combine(contentRoot, "logs", "cryptoguide-.jsonl");
        var logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Filter.ByIncludingOnly(ProviderEventFormatter.IsApproved)
            .WriteTo.Fallible(sink => sink.File(new ProviderEventFormatter(), path,
                rollingInterval: RollingInterval.Day,
                rollOnFileSizeLimit: true,
                fileSizeLimitBytes: size,
                retainedFileTimeLimit: TimeSpan.FromDays(days),
                retainedFileCountLimit: count), new FileFailureListener())
            .CreateLogger();

        return new SerilogLoggerProvider(logger, dispose: true);
    }

    private sealed class FileFailureListener : ILoggingFailureListener
    {
        private int _reported;

        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message,
            IReadOnlyCollection<LogEvent>? events, Exception? exception)
        {
            // Avoid recursion and never echo the failed event or an exception containing a path.
            if (Interlocked.Exchange(ref _reported, 1) == 0)
                Console.Error.WriteLine("Provider log file write or cleanup failed. Check permissions and disk space.");
        }
    }
}
