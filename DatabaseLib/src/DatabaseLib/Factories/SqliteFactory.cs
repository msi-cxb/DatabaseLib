using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// Creates <see cref="SqliteService"/> instances for the SQLite3 native driver.
/// Stateless — safe to reuse across the application lifetime.
/// </summary>
public sealed class SqliteFactory : IDatabaseFactory
{
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Initializes a new <see cref="SqliteFactory"/>.
    /// </summary>
    /// <param name="loggerFactory">
    /// Optional logger factory. Pass <see langword="null"/> (default) to disable logging.
    /// </param>
    public SqliteFactory(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
    }

    /// <inheritdoc/>
    public IDatabaseService CreateDatabaseService() =>
        new SqliteService(_loggerFactory.CreateLogger<SqliteService>());
}
