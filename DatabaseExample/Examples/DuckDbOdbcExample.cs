using DatabaseLib;
using Microsoft.Extensions.Logging;

namespace DatabaseExample.Examples;

/// <summary>Demonstrates DatabaseLib's DuckDB ODBC backend.</summary>
public class DuckDbOdbcExample
{
    private readonly ILoggerFactory? _loggerFactory;

    /// <param name="loggerFactory">Optional logger factory. Pass <see langword="null"/> (default) to disable logging.</param>
    public DuckDbOdbcExample(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// Connects to DuckDB via ODBC using <paramref name="connectionString"/>, runs the shared
    /// product demo, then disconnects. Missing driver or connection failures are reported to the
    /// console without throwing.
    /// </summary>
    /// <param name="connectionString">DuckDB ODBC connection string including a database file path.</param>
    public async Task RunAsync(string connectionString)
    {
        try
        {
            await using var svc = new DuckDbOdbcFactory(_loggerFactory).CreateDatabaseService();
            await svc.ConnectAsync(connectionString);
            await BackendExample.RunAsync(svc, "DuckDB-ODBC");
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
