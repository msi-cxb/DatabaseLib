using DatabaseLib;
using Microsoft.Extensions.Logging;

namespace DatabaseExample.Examples;

/// <summary>Demonstrates DatabaseLib's SQLite ODBC backend.</summary>
public class SqliteOdbcExample
{
    private readonly ILoggerFactory? _loggerFactory;

    /// <param name="loggerFactory">Optional logger factory. Pass <see langword="null"/> (default) to disable logging.</param>
    public SqliteOdbcExample(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// Connects to SQLite via ODBC using <paramref name="connectionString"/>, runs the shared
    /// product demo, then disconnects. Missing driver or connection failures are reported to the
    /// console without throwing.
    /// </summary>
    /// <param name="connectionString">SQLite ODBC connection string.</param>
    public async Task RunAsync(
        string connectionString = "Driver=SQLite3 ODBC Driver;NoWCHAR=1;Database=:memory:;")
    {
        try
        {
            await using var svc = new SqliteOdbcFactory(_loggerFactory).CreateDatabaseService();
            await svc.ConnectAsync(connectionString);
            await BackendExample.RunAsync(svc, "SQLite-ODBC");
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
