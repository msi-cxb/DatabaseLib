namespace DatabaseLib;

/// <summary>
/// Creates <see cref="IDatabaseService"/> instances for a specific backend and connection mode.
/// Factories are stateless and may be reused across the application lifetime.
/// </summary>
public interface IDatabaseFactory
{
    /// <summary>Creates a new, unconnected database service instance.</summary>
    IDatabaseService CreateDatabaseService();
}
