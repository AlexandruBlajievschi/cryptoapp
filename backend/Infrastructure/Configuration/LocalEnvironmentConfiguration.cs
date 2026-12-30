using Microsoft.Extensions.Configuration.Memory;

namespace backend.Infrastructure.Configuration;

public static class LocalEnvironmentConfiguration
{
    public static void LoadLocalEnv(ConfigurationManager configuration, string contentRootPath)
    {
        var path = Path.Combine(contentRootPath, ".env");
        if (!File.Exists(path))
            path = Path.GetFullPath(Path.Combine(contentRootPath, "..", ".env"));

        if (!File.Exists(path))
            return;

        // Match ASP.NET configuration keys without exporting secrets to the process.
        var values = DotNetEnv.Env.NoEnvVars().Load(path)
            .Where(pair => pair.Key.StartsWith("POSTGRES_", StringComparison.Ordinal)
                || pair.Key.Equals("CoinMarketCap__ApiKey", StringComparison.OrdinalIgnoreCase)
                || pair.Key.StartsWith("Stripe__", StringComparison.OrdinalIgnoreCase))
            .Select(pair => new KeyValuePair<string, string?>(
                pair.Key.Replace("__", ConfigurationPath.KeyDelimiter), pair.Value));

        // Existing configuration, including environment variables and CLI arguments, wins.
        configuration.Sources.Insert(0, new MemoryConfigurationSource { InitialData = values });
    }
}
