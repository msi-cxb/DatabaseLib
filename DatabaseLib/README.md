# DatabaseLib

A C# async database interface library targeting .NET 8. Provides a single `IDatabaseService` abstraction over SQLite3, PostgreSQL, and DuckDB — via both native ADO.NET drivers and ODBC.

## Purpose

Write database code once; swap backends by changing a single factory instantiation. All backends return `DataTable`/`DataSet` results and accept parameterized queries with `@name` placeholders.

## NuGet dependencies

| Package | Version |
|---------|---------|
| `System.Data.SQLite` | 1.0.119 |
| `DuckDB.NET.Data.Full` | 1.4.1 |
| `Npgsql` | 9.x (latest) |

Add a project reference to `DatabaseLib.csproj` (or a NuGet reference once published):

```xml
<ProjectReference Include="..\DatabaseLib\DatabaseLib.csproj" />
```

## Factory selection

| Backend | Factory class |
|---------|--------------|
| SQLite3 (native ADO.NET) | `SqliteFactory` |
| SQLite3 (ODBC) | `SqliteOdbcFactory` |
| PostgreSQL (native Npgsql) | `PostgreSqlFactory` |
| DuckDB (native DuckDB.NET) | `DuckDbFactory` |
| DuckDB (ODBC) | `DuckDbOdbcFactory` |

## Quick examples

**Connect and query:**
```csharp
IDatabaseFactory factory = new SqliteFactory();
await using IDatabaseService db = factory.CreateDatabaseService();
await db.ConnectAsync("Data Source=mydb.sqlite;Version=3;");

DataTable rows = await db.ExecuteQueryAsync(
    "SELECT * FROM users WHERE age > @min",
    new Dictionary<string, object?> { ["@min"] = 21 });
```

**Read/write full table:**
```csharp
DataTable t = await db.ReadTableAsync("orders");
t.Rows.Add(t.NewRow()); // add row, set columns…
await db.WriteTableAsync(t);
```

**Transactions:**
```csharp
await db.BeginTransactionAsync();
try { await db.CommitAsync(); }
catch { await db.RollbackAsync(); throw; }
```

**Switch backends (zero code change beyond the factory line):**
```csharp
IDatabaseFactory factory = new DuckDbFactory();
// IDatabaseFactory factory = new PostgreSqlFactory();
// IDatabaseFactory factory = new SqliteOdbcFactory();
```

## Running PostgreSQL Integration Tests

### 1. Start PostgreSQL

```bash
docker run --rm -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=postgres -p 5432:5432 postgres:16
```

Or point to an existing PostgreSQL server.

### 2. Configure test.runsettings

Copy the committed template and fill in your credentials:

```bash
cp DatabaseLib/tests/DatabaseLib.Tests/test.runsettings.template \
   DatabaseLib/tests/DatabaseLib.Tests/test.runsettings
```

Edit `test.runsettings` and replace the placeholder values:

```xml
<POSTGRES_CONN_STR>Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres;</POSTGRES_CONN_STR>
```

`test.runsettings` is gitignored — your credentials will never be committed.

### 3. Run the tests

The settings file is loaded automatically — no `--settings` flag needed:

```bash
dotnet test DatabaseLib/ --filter "Category=Integration"
```

**Precedence note**: When `test.runsettings` is present, its `POSTGRES_CONN_STR` value takes precedence over any shell environment variable of the same name.

### CI / GitHub Actions

In CI, inject the connection string as a secret — do not use `test.runsettings` (the gitignored file is absent on a fresh clone):

```yaml
- name: Run integration tests
  env:
    POSTGRES_CONN_STR: ${{ secrets.POSTGRES_CONN_STR }}
  run: dotnet test DatabaseLib/ --filter "Category=Integration"
```

## ODBC drivers

SQLite ODBC and DuckDB ODBC backends require the ODBC drivers to be installed on the host:

- **SQLite3 ODBC**: [sqliteodbc.com](http://www.ch-werner.de/sqliteodbc/) — driver name `SQLite3 ODBC Driver`
- **DuckDB ODBC**: [duckdb.org/docs/api/odbc](https://duckdb.org/docs/api/odbc/overview.html) — driver name `DuckDB Driver`

ODBC async calls are non-blocking to the caller but run synchronously on a thread-pool thread (ODBC API limitation).

## Running tests

```bash
# SQLite + DuckDB integration tests (no external dependencies)
dotnet test --filter "Category=Integration&Category!=ODBC" DatabaseLib/

# With PostgreSQL (requires running server or Docker)
export POSTGRES_CONN_STR="..."
dotnet test --filter "Category=Integration&Category!=ODBC" DatabaseLib/

# ODBC tests (requires ODBC drivers installed)
dotnet test --filter "Category=ODBC" DatabaseLib/
```
