using DatabaseLib;
using Microsoft.Extensions.Logging;

namespace DatabaseExample.Examples;

/// <summary>Demonstrates DatabaseLib's SQLite native backend.</summary>
public class SqliteExample
{
    private readonly ILoggerFactory? _loggerFactory;

    /// <param name="loggerFactory">Optional logger factory. Pass <see langword="null"/> (default) to disable logging.</param>
    public SqliteExample(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// Connects to SQLite using <paramref name="connectionString"/>, runs the shared product
    /// demo, then disconnects. Connection failures are reported to the console without throwing.
    /// </summary>
    /// <param name="connectionString">SQLite connection string. Defaults to an in-memory database.</param>
    public async Task RunAsync(string connectionString = "Data Source=:memory:;Version=3;")
    {
        try
        {
            await using var svc = new SqliteFactory(_loggerFactory).CreateDatabaseService();
            await svc.ConnectAsync(connectionString);
            await BackendExample.RunAsync(svc, "SQLite");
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
