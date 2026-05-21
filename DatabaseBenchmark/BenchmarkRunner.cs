using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using DatabaseLib;
using Microsoft.Extensions.Logging;

namespace DatabaseBenchmark;

/// <summary>Runs all benchmark operations against a single backend for all four table sizes.</summary>
public sealed class BenchmarkRunner
{
    private static readonly int[] RowCounts = [25_000];
    //private static readonly int[] RowCounts = [25_000, 50_000, 75_000, 100_000];
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromMinutes(5);

    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<BenchmarkRunner> _logger;

    public BenchmarkRunner(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<BenchmarkRunner>();
    }

    /// <summary>
    /// Benchmarks <paramref name="factory"/> at all four table sizes.
    /// If <paramref name="xferDestFactory"/> is provided, also runs the cross-backend transfer test.
    /// </summary>
    public async Task<List<BenchmarkResult>> RunAsync(
        string backendName,
        IDatabaseFactory factory,
        string connectionString,
        string? xferDestName,
        IDatabaseFactory? xferDestFactory,
        string? xferDestConnStr)
    {
        var results = new List<BenchmarkResult>();
        _logger.LogInformation("=== Benchmark: {Backend} ===", backendName);

        foreach (int rowCount in RowCounts)
        {
            _logger.LogInformation("[{Backend}] Size {RowCount:N0}", backendName, rowCount);

            await using var svc = factory.CreateDatabaseService();
            try
            {
                await svc.ConnectAsync(connectionString);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[{Backend}] Cannot connect for size {RowCount:N0}: {Msg}",
                    backendName, rowCount, ex.Message);
                AddAllSkipped(results, backendName, rowCount);
                continue;
            }

            bool abort = false;   // set true after a timeout — don't reuse the connection
            DataTable? loadedTable = null;

            // ── 1. Bulk Insert ────────────────────────────────────────────────────
            _logger.LogInformation("1. Bulk Insert");
            var r = await TimeOpAsync(async () =>
            {
                await svc.ExecuteNonQueryAsync("DROP TABLE IF EXISTS bench_large");
                // DuckDB uses CTAS (most efficient); all others CREATE then INSERT.
                bool isDuckDb = svc.DatabaseType is "DuckDB" or "DuckDB-ODBC";
                if (!isDuckDb)
                    await svc.ExecuteNonQueryAsync(GetCreateTableSql(svc.DatabaseType));
                await BulkInsertAsync(svc, rowCount);
                return rowCount;
            });
            results.Add(MakeResult(backendName, "Bulk Insert", rowCount, r, throughputRows: r.Rows));
            if (r.TimedOut) { abort = true; }
            if (abort || r.IsError) { AddSkipped(results, backendName, rowCount, 6); continue; }

            // ── 2. Full Table Scan ────────────────────────────────────────────────
            _logger.LogInformation("2. Full Table Scan");
            r = await TimeOpAsync(async () =>
            {
                var dt = await svc.ExecuteQueryAsync("SELECT * FROM bench_large");
                return dt.Rows.Count;
            });
            results.Add(MakeResult(backendName, "Full Scan", rowCount, r, throughputRows: r.Rows));
            if (r.TimedOut) { abort = true; AddSkipped(results, backendName, rowCount, 5); continue; }

            // ── 3. Filtered Query ─────────────────────────────────────────────────
            _logger.LogInformation("3. Filtered Query");
            r = await TimeOpAsync(async () =>
            {
                var dt = await svc.ExecuteQueryAsync("SELECT * FROM bench_large WHERE id % 10 = 0");
                return dt.Rows.Count;
            });
            results.Add(MakeResult(backendName, "Filtered Query", rowCount, r, throughputRows: r.Rows));
            if (r.TimedOut) { abort = true; AddSkipped(results, backendName, rowCount, 4); continue; }

            // ── 4. Scalar Aggregation ─────────────────────────────────────────────
            _logger.LogInformation("4. Scalar Aggregation");
            r = await TimeOpAsync(async () =>
            {
                await svc.ExecuteScalarAsync("SELECT COUNT(*), SUM(int1) FROM bench_large");
                return (int?)null;
            });
            results.Add(MakeResult(backendName, "Aggregation", rowCount, r, throughputRows: null));
            if (r.TimedOut) { abort = true; AddSkipped(results, backendName, rowCount, 3); continue; }

            // ── 5. ReadTableAsync ─────────────────────────────────────────────────
            _logger.LogInformation("5. ReadTableAsync");
            r = await TimeOpAsync(async () =>
            {
                loadedTable = await svc.ReadTableAsync("bench_large");
                return loadedTable.Rows.Count;
            });
            results.Add(MakeResult(backendName, "ReadTableAsync", rowCount, r, throughputRows: r.Rows));
            if (r.TimedOut) { abort = true; AddSkipped(results, backendName, rowCount, 2); continue; }

            // ── 6. WriteTableAsync (modify first 100 rows, write back) ────────────
            _logger.LogInformation("6. WriteTableAsync");
            if (loadedTable != null && !r.IsError)
            {
                r = await TimeOpAsync(async () =>
                {
                    int modCount = Math.Min(100, loadedTable.Rows.Count);
                    var col = loadedTable.Columns["int1"]!;
                    for (int i = 0; i < modCount; i++)
                    {
                        var v = Convert.ToInt64(loadedTable.Rows[i]["int1"]);
                        loadedTable.Rows[i]["int1"] = Convert.ChangeType(v + 1, col.DataType);
                    }
                    await svc.WriteTableAsync(loadedTable);
                    return modCount;
                });
                results.Add(MakeResult(backendName, "WriteTableAsync", rowCount, r, throughputRows: null));
                if (r.TimedOut) { abort = true; AddSkipped(results, backendName, rowCount, 1); continue; }
            }
            else
            {
                results.Add(Skipped(backendName, "WriteTableAsync", rowCount));
            }

            // ── 7. Cross-Backend Transfer ─────────────────────────────────────────
            _logger.LogInformation("7. Cross-Backend Transfer");
            if (xferDestFactory != null && xferDestConnStr != null && xferDestName != null)
            {
                r = await TimeOpAsync(async () =>
                    await RunTransferAsync(svc, xferDestName, xferDestFactory, xferDestConnStr, rowCount));
                results.Add(MakeResult(backendName, "Cross-Backend Transfer", rowCount, r,
                    throughputRows: r.Rows));
            }
            else
            {
                _logger.LogInformation("    skipped.");
                results.Add(Skipped(backendName, "Cross-Backend Transfer", rowCount));
            }
        }

        _logger.LogInformation("=== {Backend} complete ===", backendName);
        return results;
    }

    // ── Transfer helper ───────────────────────────────────────────────────────

    private async Task<int?> RunTransferAsync(
        IDatabaseService source,
        string destName,
        IDatabaseFactory destFactory,
        string destConnStr,
        int rowCount)
    {
        double percent = 1.0;
        int transferCap = (int)(rowCount * percent);
        _logger.LogInformation("Cross-backend transfer -> {Dest} ({Cap:N0} rows ({Percent:P0}))", destName, transferCap, percent);

        var sourceTable = await source.ExecuteQueryAsync(
            $"SELECT * FROM bench_large LIMIT {transferCap}");
        sourceTable.TableName = "bench_large";

        await using var dest = destFactory.CreateDatabaseService();
        await dest.ConnectAsync(destConnStr);

        _logger.LogInformation("    drop table...");
        await dest.ExecuteNonQueryAsync("DROP TABLE IF EXISTS bench_transfer");

        _logger.LogInformation("    GetCreateTransferTableSql");
        await dest.ExecuteNonQueryAsync(GetCreateTransferTableSql(dest.DatabaseType));

        // Get destination schema so we can convert types correctly.
        _logger.LogInformation("    get schema");
        var destSchema = await dest.ExecuteQueryAsync("SELECT * FROM bench_transfer WHERE 1=0");

        // Build a DataTable with Added rows (for WriteTableAsync) using dest column types.
        _logger.LogInformation("    clone");
        var destTable = destSchema.Clone();

        _logger.LogInformation("    bench_transfer");
        destTable.TableName = "bench_transfer";
        foreach (DataRow srcRow in sourceTable.Rows)
        {
            var destRow = destTable.NewRow();
            for (int c = 0; c < destTable.Columns.Count; c++)
            {
                var colName = destTable.Columns[c].ColumnName;
                if (!sourceTable.Columns.Contains(colName)) continue;
                var raw = srcRow[colName];
                destRow[c] = ConvertValue(raw, destTable.Columns[c].DataType);
            }
            destTable.Rows.Add(destRow);
        }

        _logger.LogInformation("    WriteTableAsync");
        await dest.WriteTableAsync(destTable);

        var count = await dest.ExecuteScalarAsync("SELECT COUNT(*) FROM bench_transfer");
        _logger.LogInformation("Transfer verified: {Count} rows in {Dest}", count, destName);

        return sourceTable.Rows.Count;
    }

    // ── Timing helper ─────────────────────────────────────────────────────────

    private record OpResult(TimeSpan? Elapsed, int? Rows, string Status, bool TimedOut)
    {
        public bool IsError => Status.StartsWith("Error:", StringComparison.Ordinal);
    }

    private async Task<OpResult> TimeOpAsync(Func<Task<int?>> fn)
    {
        var sw = Stopwatch.StartNew();
        var task = fn();
        var timeout = Task.Delay(OperationTimeout);
        var done = await Task.WhenAny(task, timeout);
        sw.Stop();

        if (done != task)
        {
            // Observe the abandoned task to prevent UnobservedTaskException.
            _ = task.ContinueWith(static t => { _ = t.Exception; },
                TaskContinuationOptions.OnlyOnFaulted);
            return new OpResult(null, null, "Timed Out", true);
        }

        try
        {
            var rows = await task;
            return new OpResult(sw.Elapsed, rows, "OK", false);
        }
        catch (Exception ex)
        {
            var msg = ex.Message.Length > 120 ? ex.Message[..120] + "…" : ex.Message;
            _logger.LogError(ex, "Operation failed: {Msg}", ex.Message);
            return new OpResult(sw.Elapsed, null, $"Error: {msg}", false);
        }
    }

    // ── Result builders ───────────────────────────────────────────────────────

    private static BenchmarkResult MakeResult(
        string backend, string op, int rowCount, OpResult r, int? throughputRows)
    {
        long? rps = null;
        if (r.Status == "OK" && throughputRows.HasValue && r.Elapsed.HasValue
            && r.Elapsed.Value.TotalSeconds > 0)
        {
            rps = (long)(throughputRows.Value / r.Elapsed.Value.TotalSeconds);
        }
        return new BenchmarkResult(backend, op, rowCount, r.Elapsed, r.Status, rps);
    }

    private static BenchmarkResult Skipped(string backend, string op, int rowCount) =>
        new(backend, op, rowCount, null, "Skipped", null);

    private static void AddSkipped(
        List<BenchmarkResult> results, string backend, int rowCount, int count)
    {
        var ops = new[]
        {
            "Full Scan", "Filtered Query", "Aggregation",
            "ReadTableAsync", "WriteTableAsync", "Cross-Backend Transfer"
        };
        foreach (var op in ops.TakeLast(count))
            results.Add(Skipped(backend, op, rowCount));
    }

    private static void AddAllSkipped(List<BenchmarkResult> results, string backend, int rowCount)
    {
        foreach (var op in new[]
        {
            "Bulk Insert", "Full Scan", "Filtered Query", "Aggregation",
            "ReadTableAsync", "WriteTableAsync", "Cross-Backend Transfer"
        })
            results.Add(Skipped(backend, op, rowCount));
    }

    // ── SQL generation ────────────────────────────────────────────────────────

    private static async Task BulkInsertAsync(IDatabaseService svc, int rowCount)
    {
        if (svc.DatabaseType is "DuckDB" or "DuckDB-ODBC")
        {
            // CTAS is DuckDB's most efficient bulk-load path — single vectorised pass.
            await svc.ExecuteNonQueryAsync(BuildDuckDbCtasSql(rowCount));
        }
        else if (svc.DatabaseType == "PostgreSQL")
        {
            // Wrap in a transaction so the engine doesn't auto-commit after every chunk.
            await svc.BeginTransactionAsync();
            try
            {
                await svc.ExecuteNonQueryAsync(BuildPostgreSqlInsertSql(rowCount));
                await svc.CommitAsync();
            }
            catch
            {
                await svc.RollbackAsync();
                throw;
            }
        }
        else
        {
            await BatchInsertSqliteAsync(svc, rowCount);
        }
    }

    private static string BuildDuckDbCtasSql(int n) => $@"
CREATE TABLE bench_large AS
SELECT
    i AS id,
    i AS int1, i*2 AS int2, i*3 AS int3, i*4 AS int4, i*5 AS int5,
    i*6 AS int6, i*7 AS int7, i*8 AS int8, i*9 AS int9, i*10 AS int10,
    i * 1.1 AS flt1, i * 2.2 AS flt2, i * 3.3 AS flt3, i * 4.4 AS flt4, i * 5.5 AS flt5,
    i * 6.6 AS flt6, i * 7.7 AS flt7, i * 8.8 AS flt8, i * 9.9 AS flt9, i * 10.0 AS flt10,
    'alpha_' || (i % 1000) AS txt1,  'beta_' || (i % 500)  AS txt2,
    'gamma_' || (i % 200)  AS txt3,  'delta_' || (i % 100) AS txt4,
    'eps_'   || (i % 50)   AS txt5,  'zeta_' || (i % 999)  AS txt6,
    'eta_'   || (i % 750)  AS txt7,  'theta_' || (i % 600) AS txt8,
    'iota_'  || (i % 400)  AS txt9,  'kappa_' || (i % 300) AS txt10,
    'lam_'   || (i % 250)  AS txt11, 'mu_'  || (i % 150)   AS txt12,
    'nu_'    || (i % 125)  AS txt13, 'xi_'  || (i % 80)    AS txt14,
    'omi_'   || (i % 60)   AS txt15, 'pi_'  || (i % 40)    AS txt16,
    'rho_'   || (i % 25)   AS txt17, 'sig_' || (i % 10)    AS txt18,
    'tau_'   || (i % 5)    AS txt19, 'ups_' || (i % 2)     AS txt20,
    (DATE '2020-01-01' + (i % 3650) * INTERVAL '1 day') AS dt1,
    (DATE '2018-06-15' + (i % 2555) * INTERVAL '1 day') AS dt2,
    (DATE '2019-03-01' + (i % 1825) * INTERVAL '1 day') AS dt3,
    (DATE '2021-01-01' + (i % 1460) * INTERVAL '1 day') AS dt4,
    (DATE '2017-07-04' + (i % 3000) * INTERVAL '1 day') AS dt5,
    (DATE '2020-12-31' + (i % 2190) * INTERVAL '1 day') AS dt6,
    (DATE '2016-01-01' + (i % 2920) * INTERVAL '1 day') AS dt7,
    (DATE '2022-06-01' + (i % 730)  * INTERVAL '1 day') AS dt8,
    (DATE '2015-09-15' + (i % 3650) * INTERVAL '1 day') AS dt9,
    (DATE '2023-01-01' + (i % 365)  * INTERVAL '1 day') AS dt10,
    (i % 2  = 0) AS bool1, (i % 3  = 0) AS bool2, (i % 5  = 0) AS bool3,
    (i % 7  = 0) AS bool4, (i % 11 = 0) AS bool5
FROM range(1, {n + 1}) t(i)";

    private static string BuildPostgreSqlInsertSql(int n) => $@"
INSERT INTO bench_large
SELECT
    i AS id,
    i AS int1, i*2 AS int2, i*3 AS int3, i*4 AS int4, i*5 AS int5,
    i*6 AS int6, i*7 AS int7, i*8 AS int8, i*9 AS int9, i*10 AS int10,
    i * 1.1 AS flt1, i * 2.2 AS flt2, i * 3.3 AS flt3, i * 4.4 AS flt4, i * 5.5 AS flt5,
    i * 6.6 AS flt6, i * 7.7 AS flt7, i * 8.8 AS flt8, i * 9.9 AS flt9, i * 10.0 AS flt10,
    'alpha_' || (i % 1000) AS txt1,  'beta_' || (i % 500)  AS txt2,
    'gamma_' || (i % 200)  AS txt3,  'delta_' || (i % 100) AS txt4,
    'eps_'   || (i % 50)   AS txt5,  'zeta_' || (i % 999)  AS txt6,
    'eta_'   || (i % 750)  AS txt7,  'theta_' || (i % 600) AS txt8,
    'iota_'  || (i % 400)  AS txt9,  'kappa_' || (i % 300) AS txt10,
    'lam_'   || (i % 250)  AS txt11, 'mu_'  || (i % 150)   AS txt12,
    'nu_'    || (i % 125)  AS txt13, 'xi_'  || (i % 80)    AS txt14,
    'omi_'   || (i % 60)   AS txt15, 'pi_'  || (i % 40)    AS txt16,
    'rho_'   || (i % 25)   AS txt17, 'sig_' || (i % 10)    AS txt18,
    'tau_'   || (i % 5)    AS txt19, 'ups_' || (i % 2)     AS txt20,
    DATE '2020-01-01' + (i % 3650) * INTERVAL '1 day' AS dt1,
    DATE '2018-06-15' + (i % 2555) * INTERVAL '1 day' AS dt2,
    DATE '2019-03-01' + (i % 1825) * INTERVAL '1 day' AS dt3,
    DATE '2021-01-01' + (i % 1460) * INTERVAL '1 day' AS dt4,
    DATE '2017-07-04' + (i % 3000) * INTERVAL '1 day' AS dt5,
    DATE '2020-12-31' + (i % 2190) * INTERVAL '1 day' AS dt6,
    DATE '2016-01-01' + (i % 2920) * INTERVAL '1 day' AS dt7,
    DATE '2022-06-01' + (i % 730)  * INTERVAL '1 day' AS dt8,
    DATE '2015-09-15' + (i % 3650) * INTERVAL '1 day' AS dt9,
    DATE '2023-01-01' + (i % 365)  * INTERVAL '1 day' AS dt10,
    (i % 2  = 0) AS bool1, (i % 3  = 0) AS bool2, (i % 5  = 0) AS bool3,
    (i % 7  = 0) AS bool4, (i % 11 = 0) AS bool5
FROM generate_series(1, {n}) AS t(i)";

    private static async Task BatchInsertSqliteAsync(IDatabaseService svc, int rowCount)
    {
        const int batchSize = 1000;

        await svc.BeginTransactionAsync();
        try
        {
            for (int batchStart = 1; batchStart <= rowCount; batchStart += batchSize)
            {
                int batchEnd = Math.Min(batchStart + batchSize - 1, rowCount);
                var sb = new StringBuilder(batchSize * 320);
                sb.Append("INSERT INTO bench_large VALUES ");
                for (int i = batchStart; i <= batchEnd; i++)
                {
                    if (i > batchStart) sb.Append(',');
                    AppendRowValues(sb, i);
                }
                await svc.ExecuteNonQueryAsync(sb.ToString());
            }
            await svc.CommitAsync();
        }
        catch
        {
            await svc.RollbackAsync();
            throw;
        }
    }

    private static void AppendRowValues(StringBuilder sb, int i)
    {
        static string D(int i, int year, int month, int day, int mod) =>
            new DateTime(year, month, day).AddDays(i % mod).ToString("yyyy-MM-dd");

        static string F(double v) => v.ToString("F6", CultureInfo.InvariantCulture);

        sb.Append('(');
        // id + 10 ints — direct Append(int) avoids intermediate string allocations
        sb.Append(i);   sb.Append(','); sb.Append(i);    sb.Append(',');
        sb.Append(i*2); sb.Append(','); sb.Append(i*3);  sb.Append(',');
        sb.Append(i*4); sb.Append(','); sb.Append(i*5);  sb.Append(',');
        sb.Append(i*6); sb.Append(','); sb.Append(i*7);  sb.Append(',');
        sb.Append(i*8); sb.Append(','); sb.Append(i*9);  sb.Append(',');
        sb.Append(i*10); sb.Append(',');
        // 10 floats — format requires a string; one allocation per value is unavoidable
        sb.Append(F(i*1.1));  sb.Append(','); sb.Append(F(i*2.2));  sb.Append(',');
        sb.Append(F(i*3.3));  sb.Append(','); sb.Append(F(i*4.4));  sb.Append(',');
        sb.Append(F(i*5.5));  sb.Append(','); sb.Append(F(i*6.6));  sb.Append(',');
        sb.Append(F(i*7.7));  sb.Append(','); sb.Append(F(i*8.8));  sb.Append(',');
        sb.Append(F(i*9.9));  sb.Append(','); sb.Append(F(i*10.0)); sb.Append(',');
        // 20 texts — split literal prefix from integer suffix to avoid per-row string allocation
        sb.Append("'alpha_"); sb.Append(i%1000); sb.Append("','beta_");  sb.Append(i%500);  sb.Append("',");
        sb.Append("'gamma_"); sb.Append(i%200);  sb.Append("','delta_"); sb.Append(i%100);  sb.Append("',");
        sb.Append("'eps_");   sb.Append(i%50);   sb.Append("','zeta_");  sb.Append(i%999);  sb.Append("',");
        sb.Append("'eta_");   sb.Append(i%750);  sb.Append("','theta_"); sb.Append(i%600);  sb.Append("',");
        sb.Append("'iota_");  sb.Append(i%400);  sb.Append("','kappa_"); sb.Append(i%300);  sb.Append("',");
        sb.Append("'lam_");   sb.Append(i%250);  sb.Append("','mu_");    sb.Append(i%150);  sb.Append("',");
        sb.Append("'nu_");    sb.Append(i%125);  sb.Append("','xi_");    sb.Append(i%80);   sb.Append("',");
        sb.Append("'omi_");   sb.Append(i%60);   sb.Append("','pi_");    sb.Append(i%40);   sb.Append("',");
        sb.Append("'rho_");   sb.Append(i%25);   sb.Append("','sig_");   sb.Append(i%10);   sb.Append("',");
        sb.Append("'tau_");   sb.Append(i%5);    sb.Append("','ups_");   sb.Append(i%2);    sb.Append("',");
        // 10 dates
        sb.Append('\''); sb.Append(D(i,2020,1,1,3650));  sb.Append("','");
        sb.Append(D(i,2018,6,15,2555)); sb.Append("','");
        sb.Append(D(i,2019,3,1,1825));  sb.Append("','");
        sb.Append(D(i,2021,1,1,1460));  sb.Append("','");
        sb.Append(D(i,2017,7,4,3000));  sb.Append("','");
        sb.Append(D(i,2020,12,31,2190)); sb.Append("','");
        sb.Append(D(i,2016,1,1,2920));  sb.Append("','");
        sb.Append(D(i,2022,6,1,730));   sb.Append("','");
        sb.Append(D(i,2015,9,15,3650)); sb.Append("','");
        sb.Append(D(i,2023,1,1,365));   sb.Append("',");
        // 5 booleans (stored as 0/1 for SQLite)
        sb.Append(i%2==0?1:0);  sb.Append(',');
        sb.Append(i%3==0?1:0);  sb.Append(',');
        sb.Append(i%5==0?1:0);  sb.Append(',');
        sb.Append(i%7==0?1:0);  sb.Append(',');
        sb.Append(i%11==0?1:0);
        sb.Append(')');
    }

    // ── Type conversion for cross-backend transfer ────────────────────────────

    private static object ConvertValue(object value, Type targetType)
    {
        if (value is DBNull || value is null) return DBNull.Value;

        // Strip null terminators that ODBC drivers sometimes embed in string values (e.g. "0\0").
        if (value is string sv && sv.IndexOf('\0') >= 0)
            value = sv.TrimEnd('\0');

        if (targetType.IsAssignableFrom(value.GetType())) return value;

        if (targetType == typeof(bool))
        {
            if (value is long l)   return l != 0;
            if (value is int  i)   return i != 0;
            if (value is string s) return s is "1" or "true" or "True" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
            return Convert.ToBoolean(value);
        }
        if (targetType == typeof(DateTime))
        {
            if (value is string s) return DateTime.Parse(s, CultureInfo.InvariantCulture);
            return Convert.ToDateTime(value);
        }
        if (targetType == typeof(DateOnly))
        {
            if (value is DateTime dt) return DateOnly.FromDateTime(dt);
            if (value is string s)    return DateOnly.Parse(s, CultureInfo.InvariantCulture);
        }
        if (targetType == typeof(long))
        {
            if (value is bool b)   return b ? 1L : 0L;
            if (value is string s && bool.TryParse(s, out var bv)) return bv ? 1L : 0L;
            return Convert.ToInt64(value);
        }
        if (targetType == typeof(int))
        {
            if (value is bool b)   return b ? 1 : 0;
            if (value is string s && bool.TryParse(s, out var bv)) return bv ? 1 : 0;
            return Convert.ToInt32(value);
        }
        if (targetType == typeof(double)) return Convert.ToDouble(value);
        if (targetType == typeof(string))
        {
            // Render booleans as "true"/"false" so engines with BOOLEAN columns accept them.
            if (value is bool b) return b ? "true" : "false";
            return value.ToString()!;
        }

        try { return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture); }
        catch { return value; }
    }

    // ── Table DDL ─────────────────────────────────────────────────────────────

    // SQLite uses TEXT for dates (avoids DateTime round-trip mismatch in SQLiteCommandBuilder)
    // and INTEGER for booleans so they survive WriteTableAsync WHERE-clause comparison.
    private static string GetCreateTableSql(string dbType) =>
        dbType is "SQLite" or "SQLite-ODBC" ? CreateTableSqlSqlite : CreateTableSql;

    private const string CreateTableSqlSqlite = """
        CREATE TABLE bench_large (
            id    INTEGER PRIMARY KEY,
            int1  INTEGER, int2  INTEGER, int3  INTEGER, int4  INTEGER, int5  INTEGER,
            int6  INTEGER, int7  INTEGER, int8  INTEGER, int9  INTEGER, int10 INTEGER,
            flt1  REAL, flt2  REAL, flt3  REAL, flt4  REAL, flt5  REAL,
            flt6  REAL, flt7  REAL, flt8  REAL, flt9  REAL, flt10 REAL,
            txt1  TEXT, txt2  TEXT, txt3  TEXT, txt4  TEXT, txt5  TEXT,
            txt6  TEXT, txt7  TEXT, txt8  TEXT, txt9  TEXT, txt10 TEXT,
            txt11 TEXT, txt12 TEXT, txt13 TEXT, txt14 TEXT, txt15 TEXT,
            txt16 TEXT, txt17 TEXT, txt18 TEXT, txt19 TEXT, txt20 TEXT,
            dt1   TEXT, dt2   TEXT, dt3   TEXT, dt4   TEXT, dt5   TEXT,
            dt6   TEXT, dt7   TEXT, dt8   TEXT, dt9   TEXT, dt10  TEXT,
            bool1 INTEGER, bool2 INTEGER, bool3 INTEGER, bool4 INTEGER, bool5 INTEGER
        )
        """;

    private const string CreateTableSql = """
        CREATE TABLE bench_large (
            id    INTEGER PRIMARY KEY,
            int1  INTEGER, int2  INTEGER, int3  INTEGER, int4  INTEGER, int5  INTEGER,
            int6  INTEGER, int7  INTEGER, int8  INTEGER, int9  INTEGER, int10 INTEGER,
            flt1  DOUBLE PRECISION, flt2  DOUBLE PRECISION, flt3  DOUBLE PRECISION,
            flt4  DOUBLE PRECISION, flt5  DOUBLE PRECISION, flt6  DOUBLE PRECISION,
            flt7  DOUBLE PRECISION, flt8  DOUBLE PRECISION, flt9  DOUBLE PRECISION, flt10 DOUBLE PRECISION,
            txt1  TEXT, txt2  TEXT, txt3  TEXT, txt4  TEXT, txt5  TEXT,
            txt6  TEXT, txt7  TEXT, txt8  TEXT, txt9  TEXT, txt10 TEXT,
            txt11 TEXT, txt12 TEXT, txt13 TEXT, txt14 TEXT, txt15 TEXT,
            txt16 TEXT, txt17 TEXT, txt18 TEXT, txt19 TEXT, txt20 TEXT,
            dt1   DATE, dt2   DATE, dt3   DATE, dt4   DATE, dt5   DATE,
            dt6   DATE, dt7   DATE, dt8   DATE, dt9   DATE, dt10  DATE,
            bool1 BOOLEAN, bool2 BOOLEAN, bool3 BOOLEAN, bool4 BOOLEAN, bool5 BOOLEAN
        )
        """;

    private static string GetCreateTransferTableSql(string dbType) =>
        dbType is "SQLite" or "SQLite-ODBC" or "DuckDB-ODBC" ? CreateTransferTableSqlSqlite : CreateTransferTableSql;

    private const string CreateTransferTableSqlSqlite = """
        CREATE TABLE bench_transfer (
            id    INTEGER PRIMARY KEY,
            int1  INTEGER, int2  INTEGER, int3  INTEGER, int4  INTEGER, int5  INTEGER,
            int6  INTEGER, int7  INTEGER, int8  INTEGER, int9  INTEGER, int10 INTEGER,
            flt1  REAL, flt2  REAL, flt3  REAL, flt4  REAL, flt5  REAL,
            flt6  REAL, flt7  REAL, flt8  REAL, flt9  REAL, flt10 REAL,
            txt1  TEXT, txt2  TEXT, txt3  TEXT, txt4  TEXT, txt5  TEXT,
            txt6  TEXT, txt7  TEXT, txt8  TEXT, txt9  TEXT, txt10 TEXT,
            txt11 TEXT, txt12 TEXT, txt13 TEXT, txt14 TEXT, txt15 TEXT,
            txt16 TEXT, txt17 TEXT, txt18 TEXT, txt19 TEXT, txt20 TEXT,
            dt1   TEXT, dt2   TEXT, dt3   TEXT, dt4   TEXT, dt5   TEXT,
            dt6   TEXT, dt7   TEXT, dt8   TEXT, dt9   TEXT, dt10  TEXT,
            bool1 INTEGER, bool2 INTEGER, bool3 INTEGER, bool4 INTEGER, bool5 INTEGER
        )
        """;

    private const string CreateTransferTableSql = """
        CREATE TABLE bench_transfer (
            id    INTEGER PRIMARY KEY,
            int1  INTEGER, int2  INTEGER, int3  INTEGER, int4  INTEGER, int5  INTEGER,
            int6  INTEGER, int7  INTEGER, int8  INTEGER, int9  INTEGER, int10 INTEGER,
            flt1  DOUBLE PRECISION, flt2  DOUBLE PRECISION, flt3  DOUBLE PRECISION,
            flt4  DOUBLE PRECISION, flt5  DOUBLE PRECISION, flt6  DOUBLE PRECISION,
            flt7  DOUBLE PRECISION, flt8  DOUBLE PRECISION, flt9  DOUBLE PRECISION, flt10 DOUBLE PRECISION,
            txt1  TEXT, txt2  TEXT, txt3  TEXT, txt4  TEXT, txt5  TEXT,
            txt6  TEXT, txt7  TEXT, txt8  TEXT, txt9  TEXT, txt10 TEXT,
            txt11 TEXT, txt12 TEXT, txt13 TEXT, txt14 TEXT, txt15 TEXT,
            txt16 TEXT, txt17 TEXT, txt18 TEXT, txt19 TEXT, txt20 TEXT,
            dt1   DATE, dt2   DATE, dt3   DATE, dt4   DATE, dt5   DATE,
            dt6   DATE, dt7   DATE, dt8   DATE, dt9   DATE, dt10  DATE,
            bool1 BOOLEAN, bool2 BOOLEAN, bool3 BOOLEAN, bool4 BOOLEAN, bool5 BOOLEAN
        )
        """;
}
