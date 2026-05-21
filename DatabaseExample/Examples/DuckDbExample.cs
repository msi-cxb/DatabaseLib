using DatabaseLib;
using Microsoft.Extensions.Logging;

namespace DatabaseExample.Examples;

/// <summary>Demonstrates DatabaseLib's DuckDB native backend.</summary>
public class DuckDbExample
{
    private readonly ILoggerFactory? _loggerFactory;

    /// <param name="loggerFactory">Optional logger factory. Pass <see langword="null"/> (default) to disable logging.</param>
    public DuckDbExample(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// Connects to DuckDB using <paramref name="connectionString"/>, runs the shared product
    /// demo, then disconnects. Connection failures are reported to the console without throwing.
    /// </summary>
    /// <param name="connectionString">DuckDB connection string. Defaults to an in-memory database.</param>
    public async Task RunAsync(string connectionString = "Data Source=:memory:")
    {
        try
        {
            await using var svc = new DuckDbFactory(_loggerFactory).CreateDatabaseService();
            await svc.ConnectAsync(connectionString);
            await BackendExample.RunAsync(svc, "DuckDB");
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
