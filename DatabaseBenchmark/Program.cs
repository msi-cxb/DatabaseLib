using DatabaseLib;
using DatabaseBenchmark;
using Microsoft.Extensions.Logging;
using Serilog;

// ── Startup ───────────────────────────────────────────────────────────────────
Directory.CreateDirectory("data");
Directory.CreateDirectory("logs");
Directory.CreateDirectory("reports");

var logFilePath = Path.GetFullPath(Path.Combine("logs", "benchmark.log"));
var reportPath  = Path.GetFullPath(Path.Combine("reports", $"benchmark-report-{DateTime.Now:yyyyMMdd-HHmmss}.md"));

// ── Logging ───────────────────────────────────────────────────────────────────
const string outputTemplate =
    "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    .WriteTo.Console(outputTemplate: outputTemplate, restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information)
    .WriteTo.File(logFilePath, outputTemplate: outputTemplate, rollingInterval: RollingInterval.Day)
    .CreateLogger();

using var loggerFactory = LoggerFactory.Create(b => b.AddSerilog());
var startupLog = loggerFactory.CreateLogger("DatabaseBenchmark.Startup");

startupLog.LogInformation("=== DatabaseLib Performance Benchmark ===");
startupLog.LogInformation("Data dir    : {DataDir}", Path.GetFullPath("data"));
startupLog.LogInformation("Log file    : {LogFile}", logFilePath);
startupLog.LogInformation("Report file : {ReportFile}", reportPath);

try
{
    // ── Backend configurations ────────────────────────────────────────────────
    string pgConnStr = Environment.GetEnvironmentVariable("POSTGRES_CONN_STR")
        ?? "Host=192.168.0.220;Port=5432;Database=postgres;Username=postgres;Password=postgres;";

    var backends = new List<(string Name, IDatabaseFactory Factory, string ConnStr)>
    {
        ("SQLite",
         new SqliteFactory(loggerFactory),
         "Data Source=data/bench.sqlite;Version=3;"),

        ("DuckDB",
         new DuckDbFactory(loggerFactory),
         "Data Source=data/bench.duckdb"),

        ("PostgreSQL",
         new PostgreSqlFactory(loggerFactory),
         pgConnStr),

        ("SQLite-ODBC",
         new SqliteOdbcFactory(loggerFactory),
         "Driver=SQLite3 ODBC Driver;NoWCHAR=1;Database=data/bench-sqlite-odbc.sqlite;"),

        ("DuckDB-ODBC",
         new DuckDbOdbcFactory(loggerFactory),
         "Driver=DuckDB Driver;Database=data/bench-duckdb-odbc.duckdb;"),
    };

    // Pick cross-backend transfer destination: next backend in the list (wraps around).
    // If there is only one backend, transfer is skipped inside BenchmarkRunner.
    string gitHash = ReportWriter.GetGitHash();
    string runDate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

    startupLog.LogInformation("Git hash    : {GitHash}", gitHash);
    startupLog.LogInformation("Run date    : {RunDate}", runDate);

    // ── Run benchmarks ────────────────────────────────────────────────────────
    var allResults = new List<BenchmarkResult>();
    var runner = new BenchmarkRunner(loggerFactory);

    for (int idx = 0; idx < backends.Count; idx++)
    {
        var (name, factory, connStr) = backends[idx];

        // Transfer destination: next backend (different from self).
        (string? xName, IDatabaseFactory? xFactory, string? xConnStr) = backends.Count > 1
            ? backends[(idx + 1) % backends.Count]
            : (null, null, null);

        var results = await runner.RunAsync(
            name, factory, connStr,
            xName, xFactory, xConnStr);

        allResults.AddRange(results);
    }

    // ── Write report ──────────────────────────────────────────────────────────
    ReportWriter.Write(allResults, gitHash, runDate, reportPath);

    startupLog.LogInformation("Report written to {ReportPath}", reportPath);
    startupLog.LogInformation("Log written to   {LogFile}", logFilePath);
    startupLog.LogInformation("=== Done. ===");
}
finally
{
    await Log.CloseAndFlushAsync();
}
