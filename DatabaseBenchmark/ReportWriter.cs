using System.Text;

namespace DatabaseBenchmark;

public static class ReportWriter
{
    public static void Write(
        IReadOnlyList<BenchmarkResult> results,
        string gitHash,
        string runDate,
        string reportPath)
    {
        var sb = new StringBuilder();

        sb.AppendLine("# DatabaseLib Performance Benchmark Report");
        sb.AppendLine();
        sb.AppendLine($"| Run Date | {runDate} |");
        sb.AppendLine($"| Git Hash | `{gitHash}` |");
        sb.AppendLine();
        sb.AppendLine("## Results");
        sb.AppendLine();
        sb.AppendLine("| Backend | Operation | Row Count | Elapsed | Rows/sec | Status |");
        sb.AppendLine("|---------|-----------|----------:|--------:|---------:|--------|");

        foreach (var r in results)
        {
            string elapsed = r.Status == "OK" && r.Elapsed.HasValue
                ? $"{r.Elapsed.Value.TotalSeconds:F2}s"
                : r.Status;

            string rps = r.RowsPerSecond.HasValue
                ? $"{r.RowsPerSecond.Value:N0}"
                : "N/A";

            sb.AppendLine($"| {r.BackendName} | {r.Operation} | {r.RowCount:N0} | {elapsed} | {rps} | {r.Status} |");
        }

        File.WriteAllText(reportPath, sb.ToString());
    }

    public static string GetGitHash()
    {
        try
        {
            using var proc = new System.Diagnostics.Process();
            proc.StartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "git",
                Arguments = "rev-parse --short HEAD",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            proc.Start();
            string hash = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit();
            return string.IsNullOrEmpty(hash) ? "unknown" : hash;
        }
        catch
        {
            return "unknown";
        }
    }
}
