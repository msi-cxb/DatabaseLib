using Microsoft.Extensions.Logging;

namespace DatabaseLib.Logging;

/// <summary>
/// Source-generated structured log event delegates for DatabaseLib.
/// All delegates use <see cref="LoggerMessage"/> source generation for allocation-free
/// level checks — disabled log levels incur no string formatting overhead.
/// Parameter values are never logged; only parameter count appears in templates.
/// </summary>
internal static partial class Log
{
    // ── Connection lifecycle (EventId 1–5) ───────────────────────────────────

    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "[{DatabaseType}] Connection opened ({RedactedConnectionString})")]
    public static partial void ConnectionOpened(this ILogger logger, string databaseType, string redactedConnectionString);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error,
        Message = "[{DatabaseType}] Connection failed ({RedactedConnectionString})")]
    public static partial void ConnectionFailed(this ILogger logger, string databaseType, string redactedConnectionString, Exception exception);

    [LoggerMessage(EventId = 3, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Connection closed")]
    public static partial void ConnectionClosed(this ILogger logger, string databaseType);

    [LoggerMessage(EventId = 4, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Service disposed")]
    public static partial void ConnectionDisposed(this ILogger logger, string databaseType);

    [LoggerMessage(EventId = 5, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Active transaction rolled back on dispose")]
    public static partial void TransactionRolledBackOnDispose(this ILogger logger, string databaseType);

    // ── Query operations (EventId 100–121) ──────────────────────────────────

    [LoggerMessage(EventId = 100, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Query executed in {ElapsedMs:F1} ms — {RowCount} row(s) ({ParameterCount} param(s)): {Sql}")]
    public static partial void QueryExecuted(this ILogger logger, string databaseType, string sql, int rowCount, double elapsedMs, int parameterCount);

    [LoggerMessage(EventId = 101, Level = LogLevel.Error,
        Message = "[{DatabaseType}] Query failed ({ParameterCount} param(s)): {Sql}")]
    public static partial void QueryFailed(this ILogger logger, string databaseType, string sql, int parameterCount, Exception exception);

    [LoggerMessage(EventId = 110, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Non-query executed in {ElapsedMs:F1} ms — {RowsAffected} row(s) affected: {Sql}")]
    public static partial void NonQueryExecuted(this ILogger logger, string databaseType, string sql, int rowsAffected, double elapsedMs);

    [LoggerMessage(EventId = 111, Level = LogLevel.Error,
        Message = "[{DatabaseType}] Non-query failed: {Sql}")]
    public static partial void NonQueryFailed(this ILogger logger, string databaseType, string sql, Exception exception);

    [LoggerMessage(EventId = 120, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Scalar executed in {ElapsedMs:F1} ms: {Sql}")]
    public static partial void ScalarExecuted(this ILogger logger, string databaseType, string sql, double elapsedMs);

    [LoggerMessage(EventId = 121, Level = LogLevel.Error,
        Message = "[{DatabaseType}] Scalar failed: {Sql}")]
    public static partial void ScalarFailed(this ILogger logger, string databaseType, string sql, Exception exception);

    // ── Table operations (EventId 200–211) ──────────────────────────────────

    [LoggerMessage(EventId = 200, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Table '{TableName}' read in {ElapsedMs:F1} ms — {RowCount} row(s)")]
    public static partial void TableRead(this ILogger logger, string databaseType, string tableName, int rowCount, double elapsedMs);

    [LoggerMessage(EventId = 201, Level = LogLevel.Error,
        Message = "[{DatabaseType}] Table '{TableName}' read failed")]
    public static partial void TableReadFailed(this ILogger logger, string databaseType, string tableName, Exception exception);

    [LoggerMessage(EventId = 210, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Table '{TableName}' written in {ElapsedMs:F1} ms")]
    public static partial void TableWritten(this ILogger logger, string databaseType, string tableName, double elapsedMs);

    [LoggerMessage(EventId = 211, Level = LogLevel.Error,
        Message = "[{DatabaseType}] Table '{TableName}' write failed")]
    public static partial void TableWriteFailed(this ILogger logger, string databaseType, string tableName, Exception exception);

    // ── Transaction operations (EventId 300–320) ────────────────────────────

    [LoggerMessage(EventId = 300, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Transaction started")]
    public static partial void TransactionStarted(this ILogger logger, string databaseType);

    [LoggerMessage(EventId = 310, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Transaction committed")]
    public static partial void TransactionCommitted(this ILogger logger, string databaseType);

    [LoggerMessage(EventId = 320, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Transaction rolled back")]
    public static partial void TransactionRolledBack(this ILogger logger, string databaseType);

    // ── Extension operations (EventId 400–401) ──────────────────────────────

    [LoggerMessage(EventId = 400, Level = LogLevel.Debug,
        Message = "[{DatabaseType}] Extension loaded in {ElapsedMs:F1} ms: {ExtensionPath}")]
    public static partial void ExtensionLoaded(this ILogger logger, string databaseType, string extensionPath, double elapsedMs);

    [LoggerMessage(EventId = 401, Level = LogLevel.Error,
        Message = "[{DatabaseType}] Extension load failed: {ExtensionPath}")]
    public static partial void ExtensionLoadFailed(this ILogger logger, string databaseType, string extensionPath, Exception exception);
}
