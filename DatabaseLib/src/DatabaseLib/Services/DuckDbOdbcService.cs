using System.Data;
using System.Data.Odbc;
using System.Diagnostics;
using System.Text;
using DatabaseLib.Internal;
using DatabaseLib.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DatabaseLib;

/// <summary>
/// DuckDB database service using the ODBC driver (requires "DuckDB Driver" installed).
/// All async operations wrap synchronous ODBC calls on a thread-pool thread via
/// <see cref="Task.Run{TResult}(Func{TResult})"/> — ODBC has no native async support.
/// Connection string format: <c>Driver=DuckDB Driver;Database={path};</c>
/// </summary>
public sealed class DuckDbOdbcService : IDatabaseService
{
    private readonly ILogger _logger;
    private OdbcConnection? _connection;
    private OdbcTransaction? _transaction;

    internal DuckDbOdbcService(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc/>
    public string DatabaseType => "DuckDB-ODBC";

    /// <inheritdoc/>
    public async Task ConnectAsync(string connectionString)
    {
        try
        {
            _connection = new OdbcConnection(connectionString);
            await Task.Run(() => _connection.Open()).ConfigureAwait(false);
            _logger.ConnectionOpened(DatabaseType, CredentialRedactor.Redact(connectionString));
        }
        catch (Exception ex)
        {
            _connection = null;
            _logger.ConnectionFailed(DatabaseType, CredentialRedactor.Redact(connectionString), ex);
            throw new DatabaseConnectionException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to open ODBC connection -> Verify the driver is installed and the connection string is correct. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public bool IsOpen() => _connection?.State == ConnectionState.Open;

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
                var (odbcSql, values) = PrepareParams(sql, parameters);
                using var cmd = BuildCommand(odbcSql, values);
                using var reader = cmd.ExecuteReader();
                var result = new DataTable();
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    // DuckDB ODBC reports VARCHAR/TEXT as SQL_WCHAR, which .NET maps to
                    // char[] rather than string. Normalise to string so callers get a
                    // consistent type regardless of Unicode mode.
                    var colType = reader.GetFieldType(i);
                    result.Columns.Add(reader.GetName(i), colType == typeof(char[]) ? typeof(string) : colType);
                }
                while (reader.Read())
                {
                    var row = result.NewRow();
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        if (reader.IsDBNull(i)) { row[i] = DBNull.Value; continue; }
                        var val = reader.GetValue(i);
                        row[i] = val is char[] chars ? new string(chars) : DecodeWChar(val);
                    }
                    result.Rows.Add(row);
                }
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
                var (odbcSql, values) = PrepareParams(sql, parameters);
                using var cmd = BuildCommand(odbcSql, values);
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
                var (odbcSql, values) = PrepareParams(sql, parameters);
                using var cmd = BuildCommand(odbcSql, values);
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
                using var adapter = new OdbcDataAdapter($"SELECT * FROM {tableName}", _connection);
                if (_transaction is not null) adapter.SelectCommand!.Transaction = _transaction;
                var result = new DataTable(tableName);
                adapter.Fill(result);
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

    /// <summary>
    /// Writes pending DataTable changes back to the database using manually generated SQL.
    /// <para><b>Note</b>: <see cref="OdbcCommandBuilder"/> is not used; SQL is generated from
    /// <see cref="DataTable.GetChanges()"/> to ensure compatibility across ODBC drivers.</para>
    /// </summary>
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

        _transaction = await Task.Run(() => _connection!.BeginTransaction()).ConfigureAwait(false);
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

    /// <summary>
    /// Converts named @param placeholders to positional ? placeholders required by ODBC,
    /// returning values in the same order as their first appearance in the SQL string.
    /// </summary>
    private static (string sql, object?[] values) PrepareParams(string sql, Dictionary<string, object?>? parameters)
    {
        if (parameters is null || parameters.Count == 0) return (sql, []);

        var values = new List<object?>();
        foreach (var (key, value) in parameters)
        {
            var placeholder = key.StartsWith('@') ? key : $"@{key}";
            if (sql.Contains(placeholder))
            {
                sql = sql.Replace(placeholder, "?");
                values.Add(value ?? DBNull.Value);
            }
        }
        return (sql, values.ToArray());
    }

    private OdbcCommand BuildCommand(string sql, object?[] values)
    {
        var cmd = new OdbcCommand(sql, _connection);
        if (_transaction is not null) cmd.Transaction = _transaction;
        foreach (var v in values)
            cmd.Parameters.Add(new OdbcParameter(string.Empty, v ?? DBNull.Value));
        return cmd;
    }

    private void WriteTableCore(DataTable table)
    {
        var changes = table.GetChanges();
        if (changes is null) return;

        var cols = table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToArray();

        foreach (DataRow row in changes.Rows)
        {
            switch (row.RowState)
            {
                case DataRowState.Added:
                    InsertRow(table.TableName, cols, row);
                    break;
                case DataRowState.Modified:
                    UpdateRow(table.TableName, cols, row);
                    break;
                case DataRowState.Deleted:
                    DeleteRow(table.TableName, cols, row);
                    break;
            }
        }
        table.AcceptChanges();
    }

    private void InsertRow(string tableName, string[] cols, DataRow row)
    {
        var colList = string.Join(", ", cols);
        var placeholders = string.Join(", ", cols.Select(_ => "?"));
        var sql = $"INSERT INTO {tableName} ({colList}) VALUES ({placeholders})";

        using var cmd = new OdbcCommand(sql, _connection);
        if (_transaction is not null) cmd.Transaction = _transaction;
        foreach (var col in cols)
            cmd.Parameters.Add(new OdbcParameter(string.Empty, row[col] ?? DBNull.Value));
        cmd.ExecuteNonQuery();
    }

    private void UpdateRow(string tableName, string[] cols, DataRow row)
    {
        var pk = cols[0];
        var setClauses = string.Join(", ", cols.Skip(1).Select(c => $"{c} = ?"));
        var sql = $"UPDATE {tableName} SET {setClauses} WHERE {pk} = ?";

        using var cmd = new OdbcCommand(sql, _connection);
        if (_transaction is not null) cmd.Transaction = _transaction;
        foreach (var col in cols.Skip(1))
            cmd.Parameters.Add(new OdbcParameter(string.Empty, row[col] ?? DBNull.Value));
        cmd.Parameters.Add(new OdbcParameter(string.Empty, row[pk, DataRowVersion.Original] ?? DBNull.Value));
        try
        {
            cmd.ExecuteNonQuery();
        }
        catch (System.Runtime.InteropServices.SEHException)
        {
            // DuckDB ODBC driver bug: SQLMoreResults crashes in the internal reader
            // cleanup after ExecuteNonQuery on UPDATE statements. The UPDATE itself
            // has already been committed before cleanup runs — swallow and continue.
        }
    }

    private void DeleteRow(string tableName, string[] cols, DataRow row)
    {
        var pk = cols[0];
        var sql = $"DELETE FROM {tableName} WHERE {pk} = ?";

        using var cmd = new OdbcCommand(sql, _connection);
        if (_transaction is not null) cmd.Transaction = _transaction;
        cmd.Parameters.Add(new OdbcParameter(string.Empty, row[pk, DataRowVersion.Original] ?? DBNull.Value));
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// DuckDB ODBC returns SQL_WCHAR data as a string where each UTF-16LE code unit
    /// occupies two chars: the real character followed by '\0'  (e.g. "A\0l\0p\0h\0a\0").
    /// Detect this pattern and re-decode the raw bytes as UTF-16LE.
    /// </summary>
    private static object DecodeWChar(object val)
    {
        if (val is not string s || s.Length < 2 || s[1] != '\0') return val;
        var bytes = new byte[s.Length];
        for (int i = 0; i < s.Length; i++) bytes[i] = (byte)s[i];
        return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
    }
}
