using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// Creates <see cref="SqliteOdbcService"/> instances for SQLite3 via ODBC.
/// Requires the "SQLite3 ODBC Driver" to be installed on the host machine.
/// Stateless — safe to reuse across the application lifetime.
/// </summary>
public sealed class SqliteOdbcFactory : IDatabaseFactory
{
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Initializes a new <see cref="SqliteOdbcFactory"/>.
    /// </summary>
    /// <param name="loggerFactory">
    /// Optional logger factory. Pass <see langword="null"/> (default) to disable logging.
    /// </param>
    public SqliteOdbcFactory(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
    }

    /// <inheritdoc/>
    public IDatabaseService CreateDatabaseService() =>
        new SqliteOdbcService(_loggerFactory.CreateLogger<SqliteOdbcService>());
}
