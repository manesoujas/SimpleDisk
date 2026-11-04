namespace SimpleDisk.Core.Policies;

/// <summary>
/// Evaluates whether a file or directory path is protected from cleanup operations.
/// </summary>
public interface IProtectedPathPolicy
{
    /// <summary>
    /// Returns true if the specified path must never be offered for cleanup or deletion.
    /// </summary>
    bool IsProtected(string path);

    /// <summary>
    /// Returns true if the specified path must never be offered for cleanup, along with the human-readable reason.
    /// </summary>
    bool IsProtected(string path, out string? reason);
}

