using System.ComponentModel;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace backend.Infrastructure.Persistence;

public static class DevelopmentDatabaseSetup
{
    public static async Task InitializeAsync(WebApplication app)
    {
        var root = app.Environment.ContentRootPath;
        if (!File.Exists(Path.Combine(root, "docker-compose.yml")))
        {
            root = Path.GetFullPath(Path.Combine(root, ".."));
        }

        if (!File.Exists(Path.Combine(root, "docker-compose.yml")))
        {
            throw new InvalidOperationException("Cannot find docker-compose.yml for the development database.");
        }

        app.Logger.LogInformation("Starting the development PostgreSQL service and waiting for it to be healthy.");
        var startInfo = new ProcessStartInfo
        {
            FileName = FindDockerExecutable(),
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "compose", "up", "--detach", "--wait", "--wait-timeout", "120", "postgres" })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(app.Lifetime.ApplicationStopping);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                "Docker CLI was not found or could not start. Install Docker Desktop and start its Linux engine.", exception);
        }

        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(output, errors);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            throw;
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Could not start development PostgreSQL. Make sure Docker Desktop's Linux engine is running. Docker reported: {await errors}");
        }

        app.Logger.LogInformation("Applying database migrations and learning seed data.");
        await using var scope = app.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.Database.MigrateAsync(timeout.Token);
        app.Logger.LogInformation("Development database is ready.");
    }

    private static string FindDockerExecutable()
    {
        // Docker Desktop supports both per-user and machine-wide Windows installs.
        if (OperatingSystem.IsWindows())
        {
            foreach (var root in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DockerDesktop"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker", "Docker")
            })
            {
                var executable = Path.Combine(root, "resources", "bin", "docker.exe");
                if (File.Exists(executable))
                {
                    return executable;
                }
            }
        }

        return "docker";
    }
}
