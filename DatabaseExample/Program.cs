using DatabaseExample.Examples;
using Microsoft.Extensions.Logging;
using Serilog;

// ── Startup: create output directories and print paths ───────────────────────
Directory.CreateDirectory("data");
Directory.CreateDirectory("logs");

var logFilePath = Path.GetFullPath(Path.Combine("logs", "example.log"));

Console.WriteLine("=== DatabaseLib Example ===");
Console.WriteLine($"Database files : {Path.GetFullPath("data")}");
Console.WriteLine($"Log file       : {logFilePath}");
Console.WriteLine();

// ── Configure Serilog ────────────────────────────────────────────────────────
const string outputTemplate =
    "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    .WriteTo.Console(outputTemplate: outputTemplate)
    .WriteTo.File(logFilePath, outputTemplate: outputTemplate, rollingInterval: RollingInterval.Day)
    .CreateLogger();

using var loggerFactory = LoggerFactory.Create(builder => builder.AddSerilog());

try
{
    // ── SQLite (native) ──────────────────────────────────────────────────────
    Console.WriteLine("--- SQLite (native) ---");
    await new SqliteExample(loggerFactory).RunAsync("Data Source=data/example.sqlite;Version=3;");
    Console.WriteLine();

    // ── DuckDB (native) ──────────────────────────────────────────────────────
    Console.WriteLine("--- DuckDB (native) ---");
    await new DuckDbExample(loggerFactory).RunAsync("Data Source=data/example.duckdb");
    Console.WriteLine();

    // ── PostgreSQL ───────────────────────────────────────────────────────────
    Console.WriteLine("--- PostgreSQL ---");
    await new PostgreSqlExample(loggerFactory).RunAsync();
    Console.WriteLine();

    // ── SQLite (ODBC) ────────────────────────────────────────────────────────
    Console.WriteLine("--- SQLite (ODBC) ---");
    await new SqliteOdbcExample(loggerFactory).RunAsync(
        "Driver=SQLite3 ODBC Driver;NoWCHAR=1;Database=data/example-sqlite-odbc.sqlite;");
    Console.WriteLine();

    // ── DuckDB (ODBC) ────────────────────────────────────────────────────────
    Console.WriteLine("--- DuckDB (ODBC) ---");
    await new DuckDbOdbcExample(loggerFactory).RunAsync(
        "Driver=DuckDB Driver;Database=data/example-duckdb-odbc.duckdb;");
    Console.WriteLine();

    Console.WriteLine("=== Done. Check data/ and logs/ for persistent output. ===");
}
finally
{
    await Log.CloseAndFlushAsync();
}
