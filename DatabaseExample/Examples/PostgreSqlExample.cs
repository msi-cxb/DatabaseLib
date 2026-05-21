using DatabaseLib;
using Microsoft.Extensions.Logging;

namespace DatabaseExample.Examples;

/// <summary>Demonstrates DatabaseLib's PostgreSQL backend.</summary>
public class PostgreSqlExample
{
    private readonly ILoggerFactory? _loggerFactory;

    /// <param name="loggerFactory">Optional logger factory. Pass <see langword="null"/> (default) to disable logging.</param>
    public PostgreSqlExample(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// Connects to PostgreSQL. If <paramref name="connectionString"/> is <see langword="null"/>,
    /// reads the <c>POSTGRES_CONN_STR</c> environment variable, falling back to a localhost default.
    /// Connection failures are reported to the console without throwing.
    /// </summary>
    /// <param name="connectionString">PostgreSQL connection string, or null to use the environment variable.</param>
    public async Task RunAsync(string? connectionString = null)
    {
        connectionString ??= Environment.GetEnvironmentVariable("POSTGRES_CONN_STR")
            ?? "Host=192.168.0.220;Port=5432;Database=postgres;Username=postgres;Password=postgres;";
        try
        {
            await using var svc = new PostgreSqlFactory(_loggerFactory).CreateDatabaseService();
            await svc.ConnectAsync(connectionString);
            await BackendExample.RunAsync(svc, "PostgreSQL");
        }
        catch (DatabaseConnectionException ex)
        {
            Console.WriteLine($"  ERROR: {ex.Message}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  UNEXPECTED ERROR: {ex.Message}");
        }
    }
}
