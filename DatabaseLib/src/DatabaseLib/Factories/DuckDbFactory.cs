using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// Creates <see cref="DuckDbService"/> instances using the DuckDB.NET native driver.
/// Stateless — safe to reuse across the application lifetime.
/// </summary>
public sealed class DuckDbFactory : IDatabaseFactory
{
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Initializes a new <see cref="DuckDbFactory"/>.
    /// </summary>
    /// <param name="loggerFactory">
    /// Optional logger factory. Pass <see langword="null"/> (default) to disable logging.
    /// </param>
    public DuckDbFactory(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
    }

    /// <inheritdoc/>
    public IDatabaseService CreateDatabaseService() =>
        new DuckDbService(_loggerFactory.CreateLogger<DuckDbService>());
}
