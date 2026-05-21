using System.Data;
using System.Diagnostics;
using DatabaseLib.Internal;
using DatabaseLib.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NpgsqlTypes;

namespace DatabaseLib;

/// <summary>
/// PostgreSQL database service using the Npgsql native driver.
/// Maintains a persistent <see cref="NpgsqlConnection"/>. Not thread-safe.
/// </summary>
public sealed class PostgreSqlService : IDatabaseService
{
    private readonly ILogger _logger;
    private NpgsqlConnection? _connection;
    private NpgsqlTransaction? _transaction;

    internal PostgreSqlService(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc/>
    public string DatabaseType => "PostgreSQL";

    /// <inheritdoc/>
    public async Task ConnectAsync(string connectionString)
    {
        try
        {
            // Npgsql's default I/O buffers are 8 KB. For wide tables on a remote server each
            // buffer fill is a socket read with network RTT — 1,900 reads × 30 ms RTT = ~57 s
            // for a 25k-row result. 1 MB buffers cut that to ~15 reads. Pooling is disabled
            // because we hold a persistent connection for the service lifetime.
            var csb = new NpgsqlConnectionStringBuilder(connectionString);
            if (csb.ReadBufferSize  <= 8192) csb.ReadBufferSize  = 1 << 20; // 1 MB
            if (csb.WriteBufferSize <= 8192) csb.WriteBufferSize = 1 << 20; // 1 MB
            csb.Pooling = false;

            _connection = new NpgsqlConnection(csb.ConnectionString);
            await _connection.OpenAsync().ConfigureAwait(false);
            _logger.ConnectionOpened(DatabaseType, CredentialRedactor.Redact(csb.ConnectionString));
        }
        catch (Exception ex)
        {
            _connection = null;
            _logger.ConnectionFailed(DatabaseType, CredentialRedactor.Redact(connectionString), ex);
            throw new DatabaseConnectionException(
                DatabaseType,
                $"[{DatabaseType}] -> Failed to connect -> Verify the server is running and the connection string is correct. ({ex.Message})",
                ex);
        }
    }

    /// <inheritdoc/>
    public bool IsOpen() => _connection?.State == System.Data.ConnectionState.Open;

    /// <inheritdoc/>
    public async Task CloseAsync()
    {
        if (_connection is not null)
        {
            await _connection.CloseAsync().ConfigureAwait(false);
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
            await using var cmd = BuildCommand(sql, parameters);
            await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
            var dt = await LoadDataTableAsync(reader).ConfigureAwait(false);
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
            await using var cmd = BuildCommand(sql, parameters);
            int rows = await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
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
            await using var cmd = BuildCommand(sql, parameters);
            var result = await cmd.ExecuteScalarAsync().ConfigureAwait(false);
            _logger.ScalarExecuted(DatabaseType, sql, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
            return result == DBNull.Value ? null : result;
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
            await using var cmd = BuildCommand($"SELECT * FROM {tableName}", null);
            await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
            var dt = await LoadDataTableAsync(reader, tableName).ConfigureAwait(false);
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
            var changes = table.GetChanges();
            if (changes is null)
            {
                _logger.TableWritten(DatabaseType, table.TableName, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
                return;
            }

            var cols = table.Columns.Cast<DataColumn>().ToArray();

            // Single pass: collect Added rows for COPY; detect whether Modified/Deleted exist.
            List<DataRow>? added = null;
            bool hasOther = false;
            foreach (DataRow row in changes.Rows)
            {
                if (row.RowState == DataRowState.Added) (added ??= []).Add(row);
                else hasOther = true;
            }

            // Wrap everything in a local transaction if no external one is active,
            // so that a COPY + adapter failure is atomic.
            NpgsqlTransaction? localTx = _transaction is null
                ? await _connection!.BeginTransactionAsync().ConfigureAwait(false)
                : null;
            try
            {
                // COPY binary import: single network round-trip for all Added rows.
                if (added is not null)
                    await BinaryImportRowsAsync(table.TableName, cols, added, _connection!).ConfigureAwait(false);

                // Adapter handles Modified and Deleted rows.
                if (hasOther)
                {
                    // Mark Added rows as Unchanged so the adapter doesn't try to re-insert them.
                    foreach (DataRow row in changes.Rows)
                        if (row.RowState == DataRowState.Added) row.AcceptChanges();

                    using var adapter = new NpgsqlDataAdapter($"SELECT * FROM {table.TableName}", _connection);
                    using var builder = new NpgsqlCommandBuilder(adapter);
                    adapter.SelectCommand!.Transaction = _transaction ?? localTx;
                    adapter.Update(changes);
                }

                if (localTx is not null) await localTx.CommitAsync().ConfigureAwait(false);
                table.AcceptChanges();
            }
            catch
            {
                if (localTx is not null) await localTx.RollbackAsync().ConfigureAwait(false);
                throw;
            }
            finally
            {
                if (localTx is not null) await localTx.DisposeAsync().ConfigureAwait(false);
            }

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

        _transaction = await _connection!.BeginTransactionAsync().ConfigureAwait(false);
        _logger.TransactionStarted(DatabaseType);
    }

    /// <inheritdoc/>
    public async Task CommitAsync()
    {
        if (_transaction is null)
            throw new InvalidOperationException($"[{DatabaseType}] No active transaction to commit.");

        await _transaction.CommitAsync().ConfigureAwait(false);
        await _transaction.DisposeAsync().ConfigureAwait(false);
        _transaction = null;
        _logger.TransactionCommitted(DatabaseType);
    }

    /// <inheritdoc/>
    public async Task RollbackAsync()
    {
        if (_transaction is null) return;
        await _transaction.RollbackAsync().ConfigureAwait(false);
        await _transaction.DisposeAsync().ConfigureAwait(false);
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
        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
            _connection = null;
        }
        _logger.ConnectionDisposed(DatabaseType);
    }

    private void GuardConnected()
    {
        if (!IsOpen())
            throw new InvalidOperationException(
                $"[{DatabaseType}] Connection is not open. Call ConnectAsync before executing queries.");
    }

    private NpgsqlCommand BuildCommand(string sql, Dictionary<string, object?>? parameters)
    {
        var cmd = new NpgsqlCommand(sql, _connection);
        if (_transaction is not null) cmd.Transaction = _transaction;
        if (parameters is not null)
        {
            foreach (var (key, value) in parameters)
                cmd.Parameters.AddWithValue(key.TrimStart('@'), value ?? DBNull.Value);
        }
        return cmd;
    }

    // Reads all rows from an open NpgsqlDataReader using ReadAsync() to avoid sync-over-async
    // overhead that dt.Load(reader) and NpgsqlDataAdapter.Fill cause with Npgsql's async-first driver.
    private static async Task<DataTable> LoadDataTableAsync(NpgsqlDataReader reader, string? tableName = null)
    {
        var dt = tableName is null ? new DataTable() : new DataTable(tableName);
        for (int i = 0; i < reader.FieldCount; i++)
            dt.Columns.Add(reader.GetName(i), reader.GetFieldType(i));

        dt.BeginLoadData(); // suspends constraint checks and index maintenance during bulk load
        try
        {
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                var row = dt.NewRow();
                for (int i = 0; i < reader.FieldCount; i++)
                    row[i] = reader.GetValue(i);
                dt.Rows.Add(row);
            }
        }
        finally
        {
            dt.EndLoadData();
        }

        dt.AcceptChanges(); // mark all rows Unchanged so WriteTableAsync only sees actual edits
        return dt;
    }

    private static async Task BinaryImportRowsAsync(
        string tableName, DataColumn[] cols, List<DataRow> rows, NpgsqlConnection conn)
    {
        var colList = string.Join(", ", cols.Select(c => c.ColumnName));
        await using var writer = await conn.BeginBinaryImportAsync(
            $"COPY {tableName} ({colList}) FROM STDIN (FORMAT BINARY)").ConfigureAwait(false);

        foreach (var row in rows)
        {
            await writer.StartRowAsync().ConfigureAwait(false);
            foreach (var col in cols)
            {
                var val = row[col.ColumnName];
                if (val is null || val is DBNull) { await writer.WriteNullAsync().ConfigureAwait(false); continue; }

                // Dispatch on runtime type so Npgsql receives a strongly-typed value.
                switch (val)
                {
                    case bool     v: await writer.WriteAsync(v, NpgsqlDbType.Boolean).ConfigureAwait(false);  break;
                    case short    v: await writer.WriteAsync(v, NpgsqlDbType.Smallint).ConfigureAwait(false); break;
                    case int      v: await writer.WriteAsync(v, NpgsqlDbType.Integer).ConfigureAwait(false);  break;
                    case long     v: await writer.WriteAsync(v, NpgsqlDbType.Bigint).ConfigureAwait(false);   break;
                    case float    v: await writer.WriteAsync(v, NpgsqlDbType.Real).ConfigureAwait(false);     break;
                    case double   v: await writer.WriteAsync(v, NpgsqlDbType.Double).ConfigureAwait(false);   break;
                    case decimal  v: await writer.WriteAsync(v, NpgsqlDbType.Numeric).ConfigureAwait(false);  break;
                    case string   v: await writer.WriteAsync(v, NpgsqlDbType.Text).ConfigureAwait(false);     break;
                    // Npgsql maps both DATE and TIMESTAMP columns to DateTime in DataTable.
                    // Use the midnight heuristic: no time component → DATE wire format.
                    case DateTime v: await writer.WriteAsync(v,
                        v.TimeOfDay == TimeSpan.Zero ? NpgsqlDbType.Date : NpgsqlDbType.Timestamp)
                        .ConfigureAwait(false); break;
                    case DateOnly v: await writer.WriteAsync(v, NpgsqlDbType.Date).ConfigureAwait(false);     break;
                    default: await writer.WriteAsync(val.ToString()!, NpgsqlDbType.Text).ConfigureAwait(false); break;
                }
            }
        }
        await writer.CompleteAsync().ConfigureAwait(false);
    }
}
