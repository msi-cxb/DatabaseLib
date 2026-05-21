using System.Data;
using System.Diagnostics;
using DatabaseLib.Internal;
using DatabaseLib.Logging;
using DuckDB.NET.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// DuckDB database service using the DuckDB.NET native driver.
/// Maintains a persistent <see cref="DuckDBConnection"/>. Not thread-safe.
/// </summary>
public sealed class DuckDbService : IDatabaseService
{
    private readonly ILogger _logger;
    private DuckDBConnection? _connection;
    private DuckDBTransaction? _transaction;

    internal DuckDbService(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc/>
    public string DatabaseType => "DuckDB";

    /// <inheritdoc/>
    public async Task ConnectAsync(string connectionString)
    {
        try
        {
            _connection = new DuckDBConnection(connectionString);
            await Task.Run(() => _connection.Open()).ConfigureAwait(false);
            _logger.ConnectionOpened(DatabaseType, CredentialRedactor.Redact(connectionString));
        }
        catch (Exception ex)
        {
            _connection = null;
            _logger.ConnectionFailed(DatabaseType, CredentialRedactor.Redact(connectionString), ex);
            throw new DatabaseConnectionException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to open connection -> Verify the connection string and that the path is accessible. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public bool IsOpen() =>
        _connection?.State == ConnectionState.Open;

    /// <inheritdoc/>
    public async Task CloseAsync()
    {
        if (_connection is not null)
        {
            await Task.Run(() => _connection.Close()).ConfigureAwait(false);
            _logger.ConnectionClosed(DatabaseType);
        }
    }

    /// <inheritdoc/>
    public async Task<DataTable> ExecuteQueryAsync(string sql, Dictionary<string, object?>? parameters = null)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            var dt = await Task.Run(() =>
            {
                using var cmd = BuildCommand(sql, parameters);
                using var reader = cmd.ExecuteReader();
                var result = new DataTable();
                result.Load(reader);
                return result;
            }).ConfigureAwait(false);
            _logger.QueryExecuted(DatabaseType, sql, dt.Rows.Count,
                Stopwatch.GetElapsedTime(ts).TotalMilliseconds, parameters?.Count ?? 0);
            return dt;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.QueryFailed(DatabaseType, sql, parameters?.Count ?? 0, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Query failed -> Check the SQL syntax and parameter names. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task<int> ExecuteNonQueryAsync(string sql, Dictionary<string, object?>? parameters = null)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            int rows = await Task.Run(() =>
            {
                using var cmd = BuildCommand(sql, parameters);
                return cmd.ExecuteNonQuery();
            }).ConfigureAwait(false);
            _logger.NonQueryExecuted(DatabaseType, sql, rows, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
            return rows;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.NonQueryFailed(DatabaseType, sql, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Non-query failed -> Check the SQL syntax and parameter names. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task<object?> ExecuteScalarAsync(string sql, Dictionary<string, object?>? parameters = null)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            object? value = await Task.Run(() =>
            {
                using var cmd = BuildCommand(sql, parameters);
                var result = cmd.ExecuteScalar();
                return result == DBNull.Value ? null : result;
            }).ConfigureAwait(false);
            _logger.ScalarExecuted(DatabaseType, sql, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
            return value;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.ScalarFailed(DatabaseType, sql, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Scalar query failed -> Check the SQL syntax and parameter names. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task<DataTable> ReadTableAsync(string tableName)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            var dt = await Task.Run(() =>
            {
                using var cmd = BuildCommand($"SELECT * FROM {tableName}", null);
                using var reader = cmd.ExecuteReader();
                var result = new DataTable(tableName);
                result.Load(reader);
                return result;
            }).ConfigureAwait(false);
            _logger.TableRead(DatabaseType, tableName, dt.Rows.Count,
                Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
            return dt;
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.TableReadFailed(DatabaseType, tableName, ex);
            throw new DatabaseQueryException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to read table '{tableName}' -> Confirm the table exists in the database. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task WriteTableAsync(DataTable table)
    {
        GuardConnected();
        long ts = Stopwatch.GetTimestamp();
        try
        {
            await Task.Run(() => WriteTableCore(table)).ConfigureAwait(false);
            _logger.TableWritten(DatabaseType, table.TableName, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
        }
        catch (DatabaseLibException) { throw; }
        catch (Exception ex)
        {
            _logger.TableWriteFailed(DatabaseType, table.TableName, ex);
            throw new DatabaseWriteException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to write table '{table.TableName}' -> Ensure the table exists and the DataTable schema matches. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public async Task BeginTransactionAsync()
    {
        GuardConnected();
        if (_transaction is not null)
            throw new InvalidOperationException($"[{DatabaseType}] A transaction is already active. Call CommitAsync or RollbackAsync first.");

        _transaction = await Task.Run(() =>
            (DuckDBTransaction)_connection!.BeginTransaction()).ConfigureAwait(false);
        _logger.TransactionStarted(DatabaseType);
    }

    /// <inheritdoc/>
    public async Task CommitAsync()
    {
        if (_transaction is null)
            throw new InvalidOperationException($"[{DatabaseType}] No active transaction to commit.");

        await Task.Run(() => _transaction.Commit()).ConfigureAwait(false);
        _transaction = null;
        _logger.TransactionCommitted(DatabaseType);
    }

    /// <inheritdoc/>
    public async Task RollbackAsync()
    {
        if (_transaction is null) return;
        await Task.Run(() => _transaction.Rollback()).ConfigureAwait(false);
        _transaction = null;
        _logger.TransactionRolledBack(DatabaseType);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_transaction is not null)
            _logger.TransactionRolledBackOnDispose(DatabaseType);
        await RollbackAsync().ConfigureAwait(false);
        await CloseAsync().ConfigureAwait(false);
        _connection?.Dispose();
        _connection = null;
        _logger.ConnectionDisposed(DatabaseType);
    }

    private void GuardConnected()
    {
        if (!IsOpen())
            throw new InvalidOperationException(
                $"[{DatabaseType}] Connection is not open. Call ConnectAsync before executing queries.");
    }

    private DuckDBCommand BuildCommand(string sql, Dictionary<string, object?>? parameters)
    {
        var cmd = _connection!.CreateCommand();
        if (_transaction is not null) cmd.Transaction = _transaction;
        if (parameters is not null)
        {
            // DuckDB uses $name placeholders; translate @name -> $name in SQL.
            foreach (var key in parameters.Keys)
            {
                var bare = key.TrimStart('@');
                sql = sql.Replace($"@{bare}", $"${bare}");
            }
            cmd.CommandText = sql;
            foreach (var (key, value) in parameters)
                cmd.Parameters.Add(new DuckDBParameter(key.TrimStart('@'), value ?? DBNull.Value));
        }
        else
        {
            cmd.CommandText = sql;
        }
        return cmd;
    }

    private void WriteTableCore(DataTable table)
    {
        // DuckDB.NET does not provide a DataAdapter with CommandBuilder support,
        // so we generate SQL from DataTable.GetChanges() manually.
        var changes = table.GetChanges();
        if (changes is null) return;

        var cols = table.Columns.Cast<DataColumn>().ToArray();
        var colNames = cols.Select(c => c.ColumnName).ToArray();

        // Single pass: collect Added rows for the appender; dispatch Modified/Deleted immediately.
        // Appender bypasses SQL entirely but cannot be used inside an explicit transaction.
        List<DataRow>? added = null;
        foreach (DataRow row in changes.Rows)
        {
            switch (row.RowState)
            {
                case DataRowState.Added:
                    (added ??= []).Add(row);
                    break;
                case DataRowState.Modified:
                    UpdateRow(table.TableName, colNames, row);
                    break;
                case DataRowState.Deleted:
                    DeleteRow(table.TableName, colNames, row);
                    break;
            }
        }

        if (added is not null)
        {
            if (_transaction is null)
                AppendRows(table.TableName, cols, added);
            else
                foreach (var row in added) InsertRow(table.TableName, colNames, row);
        }
    }

    private void AppendRows(string tableName, DataColumn[] cols, List<DataRow> rows)
    {
        using var appender = _connection!.CreateAppender(tableName);
        foreach (var row in rows)
        {
            var r = appender.CreateRow();
            foreach (var col in cols)
            {
                var val = row[col.ColumnName];
                if (val is null || val is DBNull) { r.AppendNullValue(); continue; }

                // Dispatch on the column's declared CLR type.
                switch (val)
                {
                    case bool    v: r.AppendValue(v); break;
                    case byte    v: r.AppendValue(v); break;
                    case short   v: r.AppendValue(v); break;
                    case int     v: r.AppendValue(v); break;
                    case long    v: r.AppendValue(v); break;
                    case float   v: r.AppendValue(v); break;
                    case double  v: r.AppendValue(v); break;
                    case decimal v: r.AppendValue(v); break;
                    case string  v: r.AppendValue(v); break;
                    case DateOnly  v: r.AppendValue(v); break;
                    case DateTime  v: r.AppendValue(v); break;
                    // Fallback: will throw on an unsupported type.
                    default: r.AppendValue(val.ToString()!); break;
                }
            }
            r.EndRow();
        }
    }

    private void InsertRow(string tableName, string[] cols, DataRow row)
    {
        var colList = string.Join(", ", cols);
        var paramList = string.Join(", ", cols.Select((c, i) => $"${i + 1}"));
        var sql = $"INSERT INTO {tableName} ({colList}) VALUES ({paramList})";

        using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        if (_transaction is not null) cmd.Transaction = _transaction;
        for (int i = 0; i < cols.Length; i++)
            cmd.Parameters.Add(new DuckDBParameter($"{i + 1}", row[cols[i]] ?? DBNull.Value));
        cmd.ExecuteNonQuery();
    }

    private void UpdateRow(string tableName, string[] cols, DataRow row)
    {
        // Use first column as primary key surrogate (the row's original value).
        var pk = cols[0];
        var setClauses = string.Join(", ", cols.Skip(1).Select((c, i) => $"{c} = ${i + 1}"));
        var sql = $"UPDATE {tableName} SET {setClauses} WHERE {pk} = ${cols.Length}";

        using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        if (_transaction is not null) cmd.Transaction = _transaction;
        int idx = 1;
        foreach (var c in cols.Skip(1))
            cmd.Parameters.Add(new DuckDBParameter($"{idx++}", row[c] ?? DBNull.Value));
        cmd.Parameters.Add(new DuckDBParameter($"{idx}", row[pk, DataRowVersion.Original] ?? DBNull.Value));
        cmd.ExecuteNonQuery();
    }

    private void DeleteRow(string tableName, string[] cols, DataRow row)
    {
        var pk = cols[0];
        var sql = $"DELETE FROM {tableName} WHERE {pk} = $1";

        using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        if (_transaction is not null) cmd.Transaction = _transaction;
        cmd.Parameters.Add(new DuckDBParameter("1", row[pk, DataRowVersion.Original] ?? DBNull.Value));
        cmd.ExecuteNonQuery();
    }
}
