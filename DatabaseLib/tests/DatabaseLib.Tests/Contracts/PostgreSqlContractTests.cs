using NUnit.Framework;

namespace DatabaseLib.Tests.Contracts;

[TestFixture]
[Category("Integration")]
public class PostgreSqlContractTests : IDatabaseServiceContractTests
{
    protected override IDatabaseFactory CreateFactory() => new PostgreSqlFactory();

    protected override string BadConnectionString =>
        "Host=127.0.0.1;Port=9;Database=no;Username=no;Password=no;Timeout=1;Command Timeout=1;";

    protected override string ValidConnectionString =>
        Environment.GetEnvironmentVariable("POSTGRES_CONN_STR")
        ?? "Host=localhost;Port=5432;Database=testdb;Username=postgres;Password=test;";
}
