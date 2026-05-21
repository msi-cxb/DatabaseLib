using System.Text.RegularExpressions;

namespace DatabaseLib.Internal;

/// <summary>
/// Redacts credential values from ADO.NET connection strings before they appear in log output.
/// Matched keywords (case-insensitive): Password, Pwd, User Id, Username, User.
/// Replacement value is always <c>***</c>.
/// </summary>
internal static partial class CredentialRedactor
{
    [GeneratedRegex(@"(?i)(password|pwd|user\s+id|username|user)=([^;]*)", RegexOptions.None)]
    private static partial Regex CredentialPattern();

    /// <summary>
    /// Returns <paramref name="connectionString"/> with all credential values replaced by <c>***</c>.
    /// Returns an empty string if the input is null or empty.
    /// </summary>
    public static string Redact(string? connectionString)
    {
        if (string.IsNullOrEmpty(connectionString)) return string.Empty;
        return CredentialPattern().Replace(connectionString, "$1=***");
    }
}
