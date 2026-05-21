using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// Creates <see cref="PostgreSqlService"/> instances using the Npgsql native driver.
/// Stateless — safe to reuse across the application lifetime.
/// </summary>
public sealed class PostgreSqlFactory : IDatabaseFactory
{
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Initializes a new <see cref="PostgreSqlFactory"/>.
    /// </summary>
    /// <param name="loggerFactory">
    /// Optional logger factory. Pass <see langword="null"/> (default) to disable logging.
    /// </param>
    public PostgreSqlFactory(ILoggerFactory? loggerFactory = null)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
    }

    /// <inheritdoc/>
    public IDatabaseService CreateDatabaseService() =>
        new PostgreSqlService(_loggerFactory.CreateLogger<PostgreSqlService>());
}
