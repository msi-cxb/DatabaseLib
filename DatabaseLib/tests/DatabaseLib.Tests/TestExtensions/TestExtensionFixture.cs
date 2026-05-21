using System.Reflection;

namespace DatabaseLib.Tests.TestExtensions;

internal static class TestExtensionFixture
{
    private const string ResourceName = "DatabaseLib.Tests.TestExtensions.testlib.dll";

    // Returns path to extracted testlib.dll; caller must pass returned path to Cleanup().
    internal static string ExtractTestLib()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' not found.");

        // SQLite derives the entry-point name from the DLL filename, so the file
        // must be named "testlib.dll" so SQLite finds sqlite3_testlib_init.
        string dir = Path.Combine(Path.GetTempPath(), $"testlib_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "testlib.dll");
        using var file = File.Create(path);
        stream.CopyTo(file);
        return path;
    }

    // Deletes the temp directory created by ExtractTestLib.
    internal static void Cleanup(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (dir != null && Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }
}
