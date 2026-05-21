namespace DatabaseBenchmark;

/// <summary>Result for one operation on one backend at one row-count size.</summary>
public record BenchmarkResult(
    string BackendName,
    string Operation,
    int RowCount,
    TimeSpan? Elapsed,
    string Status,         // "OK", "Timed Out", "Skipped", or "Error: ..."
    long? RowsPerSecond    // null = N/A or not applicable
);
