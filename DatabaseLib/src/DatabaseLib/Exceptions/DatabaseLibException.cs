namespace DatabaseLib;

/// <summary>
/// Base exception for all DatabaseLib errors.
/// Message format: <c>[{DatabaseType}] -> {what went wrong} -> {how to resolve}</c>
/// </summary>
public class DatabaseLibException : Exception
{
    /// <summary>The database backend that produced this error (e.g., "SQLite", "PostgreSQL", "DuckDB").</summary>
    public string DatabaseType { get; }

    /// <summary>
    /// Initializes a new instance of <see cref="DatabaseLibException"/>.
    /// </summary>
    /// <param name="databaseType">The backend type identifier.</param>
    /// <param name="message">Human-readable description following format: [{DatabaseType}] -> {what} -> {how to resolve}</param>
    /// <param name="inner">The original driver exception, if any.</param>
    public DatabaseLibException(string databaseType, string message, Exception? inner = null)
        : base(message, inner)
    {
        DatabaseType = databaseType;
    }
}

/// <summary>
/// Thrown when a database connection cannot be opened or closed.
/// </summary>
public class DatabaseConnectionException : DatabaseLibException
{
    /// <inheritdoc cref="DatabaseLibException(string, string, Exception?)"/>
    public DatabaseConnectionException(string databaseType, string message, Exception? inner = null)
        : base(databaseType, message, inner) { }
}

/// <summary>
/// Thrown when a SQL statement fails to execute (SELECT, INSERT, UPDATE, DELETE, scalar).
/// </summary>
public class DatabaseQueryException : DatabaseLibException
{
    /// <inheritdoc cref="DatabaseLibException(string, string, Exception?)"/>
    public DatabaseQueryException(string databaseType, string message, Exception? inner = null)
        : base(databaseType, message, inner) { }
}

/// <summary>
/// Thrown when a DataTable write-back operation fails.
/// </summary>
public class DatabaseWriteException : DatabaseLibException
{
    /// <inheritdoc cref="DatabaseLibException(string, string, Exception?)"/>
    public DatabaseWriteException(string databaseType, string message, Exception? inner = null)
        : base(databaseType, message, inner) { }
}

/// <summary>
/// Thrown when a SQLite extension fails to load.
/// Message format: <c>[SQLite] -> Failed to load extension '{path}' -> {how to resolve}</c>
/// </summary>
public class DatabaseExtensionException : DatabaseLibException
{
    /// <inheritdoc cref="DatabaseLibException(string, string, Exception?)"/>
    public DatabaseExtensionException(string databaseType, string message, Exception? inner = null)
        : base(databaseType, message, inner) { }
}
