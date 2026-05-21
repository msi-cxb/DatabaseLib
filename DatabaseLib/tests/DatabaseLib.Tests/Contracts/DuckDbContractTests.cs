using NUnit.Framework;

namespace DatabaseLib.Tests.Contracts;

[TestFixture]
public class DuckDbContractTests : IDatabaseServiceContractTests
{
    protected override IDatabaseFactory CreateFactory() => new DuckDbFactory();

    protected override string BadConnectionString =>
        @"Data Source=Z:\nonexistent\deeply\nested\folder\db.duckdb";

    protected override string ValidConnectionString => "Data Source=:memory:";
}
