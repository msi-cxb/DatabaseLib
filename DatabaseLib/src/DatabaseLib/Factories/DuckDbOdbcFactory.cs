using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// Creates <see cref="DuckDbOdbcService"/> instances for DuckDB via ODBC.
/// Requires the "DuckDB Driver" ODBC driver to be installed on the host machine.
/// Stateless — safe to reuse across the application lifetime.
/// </summary>
public sealed class DuckDbOdbcFactory : IDatabaseFactory
{
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Initializes a new <see cref="DuckDbOdbcFactory"/>.
    /// </summary>
    /// <param name="loggerFactory">
    /// Optional logger factory. Pass <see langword="null"/> (default) to disable logging.
    /// </param>
    public DuckDbOdbcFactory(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
    }

    /// <inheritdoc/>
    public IDatabaseService CreateDatabaseService() =>
        new DuckDbOdbcService(_loggerFactory.CreateLogger<DuckDbOdbcService>());
}
