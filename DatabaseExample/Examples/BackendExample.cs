using System.Data;
using DatabaseLib;

namespace DatabaseExample.Examples;

/// <summary>Shared demo operations run identically against every IDatabaseService.</summary>
public static class BackendExample
{
    /// <summary>
    /// Drops and re-creates a <c>products</c> table, inserts two seed rows, queries them,
    /// adds a third row via the DataTable API, then prints the final row count.
    /// </summary>
    /// <param name="svc">An open database service to run operations against.</param>
    /// <param name="label">Label used in console output to identify the backend.</param>
    public static async Task RunAsync(IDatabaseService svc, string label)
    {
        // Re-create table so repeated runs start clean.
        await svc.ExecuteNonQueryAsync("DROP TABLE IF EXISTS products");
        await svc.ExecuteNonQueryAsync(
            "CREATE TABLE products (id INTEGER PRIMARY KEY, name TEXT NOT NULL, price REAL NOT NULL)");

        // Insert seed rows via parameterised statements.
        await svc.ExecuteNonQueryAsync(
            "INSERT INTO products (id, name, price) VALUES (@id, @name, @price)",
            new Dictionary<string, object?> { ["@id"] = 1, ["@name"] = "Widget", ["@price"] = 9.99 });
        await svc.ExecuteNonQueryAsync(
            "INSERT INTO products (id, name, price) VALUES (@id, @name, @price)",
            new Dictionary<string, object?> { ["@id"] = 2, ["@name"] = "Gadget", ["@price"] = 24.99 });

        // Query and display all rows.
        DataTable dt = await svc.ExecuteQueryAsync("SELECT * FROM products ORDER BY id");
        Console.WriteLine($"  Query returned {dt.Rows.Count} rows:");
        foreach (DataRow row in dt.Rows)
            Console.WriteLine($"    id={row["id"]}  name={row["name"]}  price={row["price"]}");

        // Read table, add a new row via DataTable change-tracking, write back.
        DataTable table = await svc.ReadTableAsync("products");
        DataRow newRow = table.NewRow();
        newRow["id"] = 3;
        newRow["name"] = "Doohick";
        newRow["price"] = 4.99;
        table.Rows.Add(newRow);
        await svc.WriteTableAsync(table);

        // Print final count.
        object? count = await svc.ExecuteScalarAsync("SELECT COUNT(*) FROM products");
        Console.WriteLine($"  [{label}] Final count: {count} rows");
    }
}
