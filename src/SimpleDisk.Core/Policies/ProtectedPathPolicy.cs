namespace SimpleDisk.Core.Policies;

/// <summary>
/// Default implementation of <see cref="IProtectedPathPolicy"/> enforcing non-negotiable Windows safety rules,
/// including protection against path traversal (..\), trailing dots/spaces, 8.3 short names, and \\?\ prefixes.
/// </summary>
public sealed class ProtectedPathPolicy : IProtectedPathPolicy
{
    private static readonly HashSet<string> ProtectedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "pagefile.sys",
        "hiberfil.sys",
        "swapfile.sys",
        "bootmgr",
        "bootnxt",
        "ntldr",
        "bcd"
    };

    private static readonly HashSet<string> ProtectedRootFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows",
        "WINNT",
        "Program Files",
        "Program Files (x86)",
        "PROGRA~1",
        "PROGRA~2",
        "System Volume Information",
        "SYSTEM~1",
        "$Recycle.Bin",
        "$RECYCLE.BIN",
        "Recovery",
        "Boot",
        "EFI",
        "PerfLogs",
        "Config.Msi"
    };

    private static readonly HashSet<string> AppDataSubRoots = new(StringComparer.OrdinalIgnoreCase)
    {
        "Local",
        "LocalLow",
        "Roaming"
    };

    public bool IsProtected(string path) => IsProtected(path, out _);

    public bool IsProtected(string path, out string? reason)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            reason = "Empty or unspecified path is protected.";
            return true;
        }

        if (ContainsTraversalSegment(path))
        {
            reason = "Relative path traversal ('..') is strictly prohibited.";
            return true;
        }

        var segments = CanonicalizeAndSplitSegments(path, out var isUncPath);

        if (segments.Count == 0)
        {
            reason = "Root or invalid path is protected.";
            return true;
        }

        if (isUncPath && segments.Count <= 2)
        {
            reason = "UNC server or share root cannot be modified or deleted.";
            return true;
        }

        // Drive root itself (e.g., "C:")
        if (segments.Count == 1 && segments[0].EndsWith(':'))
        {
            reason = "Drive root directory cannot be modified or deleted.";
            return true;
        }

        var fileName = segments[^1];
        if (ProtectedFileNames.Contains(fileName))
        {
            reason = $"System boot or paging file '{fileName}' is strictly protected.";
            return true;
        }

        // Any path inside System Volume Information or $Recycle.Bin at any level
        foreach (var segment in segments)
        {
            if (string.Equals(segment, "System Volume Information", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(segment, "SYSTEM~1", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(segment, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
            {
                reason = $"System metadata folder '{segment}' is strictly protected.";
                return true;
            }
        }

        var rootOffset = isUncPath ? 2 : 1;
        if (segments.Count > rootOffset && (isUncPath || segments[0].EndsWith(':')))
        {
            var topFolder = segments[rootOffset];

            if (ProtectedRootFolderNames.Contains(topFolder))
            {
                reason = $"Protected operating system or application directory '{topFolder}'.";
                return true;
            }

            // ProgramData root (and 8.3 short name PROGRA~3) and critical system areas
            if (string.Equals(topFolder, "ProgramData", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(topFolder, "PROGRA~3", StringComparison.OrdinalIgnoreCase))
            {
                if (segments.Count == rootOffset + 1)
                {
                    reason = "ProgramData root directory is protected.";
                    return true;
                }

                if (segments.Count >= rootOffset + 2 &&
                    (string.Equals(segments[rootOffset + 1], "Microsoft", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(segments[rootOffset + 1], "MICROS~1", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(segments[rootOffset + 1], "Package Cache", StringComparison.OrdinalIgnoreCase)))
                {
                    reason = "ProgramData system component directory is protected.";
                    return true;
                }
            }

            // Users root, User profile root, and AppData structural roots
            if (string.Equals(topFolder, "Users", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(topFolder, "Documents and Settings", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(topFolder, "DOCUME~1", StringComparison.OrdinalIgnoreCase))
            {
                if (segments.Count == rootOffset + 1)
                {
                    reason = "Users root directory is protected.";
                    return true;
                }

                if (segments.Count == rootOffset + 2)
                {
                    reason = "User profile root directory is protected.";
                    return true;
                }

                if (segments.Count >= rootOffset + 3 &&
                    string.Equals(segments[rootOffset + 2], "AppData", StringComparison.OrdinalIgnoreCase))
                {
                    if (segments.Count == rootOffset + 3)
                    {
                        reason = "AppData root directory is protected.";
                        return true;
                    }

                    if (segments.Count == rootOffset + 4 && AppDataSubRoots.Contains(segments[rootOffset + 3]))
                    {
                        reason = $"AppData\\{segments[rootOffset + 3]} root directory is protected.";
                        return true;
                    }

                    // Protect Windows/Microsoft credential & crypto stores inside AppData
                    if (segments.Any(s =>
                        string.Equals(s, "Credentials", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(s, "Protect", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(s, "Crypto", StringComparison.OrdinalIgnoreCase)))
                    {
                        reason = "User credential and cryptographic key storage is strictly protected.";
                        return true;
                    }
                }

                // Protect .ssh and .gnupg key directories in user profiles
                if (segments.Count >= rootOffset + 3 &&
                    (string.Equals(segments[rootOffset + 2], ".ssh", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(segments[rootOffset + 2], ".gnupg", StringComparison.OrdinalIgnoreCase)))
                {
                    reason = $"User key directory '{segments[rootOffset + 2]}' is strictly protected.";
                    return true;
                }
            }
        }

        reason = null;
        return false;
    }

    private static List<string> CanonicalizeAndSplitSegments(string rawPath, out bool isUncPath)
    {
        var normalized = rawPath.Trim().Replace('/', '\\');
        isUncPath = false;

        if (normalized.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[8..];
            isUncPath = true;
        }
        else if (normalized.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase) ||
                 normalized.StartsWith(@"\\.\,", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[4..];
        }
        else if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
            isUncPath = true;
        }

        var rawParts = normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var resolved = new List<string>(rawParts.Length);

        foreach (var rawPart in rawParts)
        {
            var trimmedSpaces = rawPart.Trim();
            if (trimmedSpaces == ".")
            {
                continue;
            }

            if (trimmedSpaces == "..")
            {
                var minRootSegments = isUncPath ? 2 : 1;
                if (resolved.Count > minRootSegments)
                {
                    resolved.RemoveAt(resolved.Count - 1);
                }

                continue;
            }

            // Windows strips trailing dots and spaces from path segments
            var cleanPart = rawPart.TrimEnd('.', ' ');
            if (string.IsNullOrEmpty(cleanPart))
            {
                continue;
            }

            resolved.Add(cleanPart);
        }

        return resolved;
    }

    private static bool ContainsTraversalSegment(string rawPath)
    {
        var normalized = rawPath.Trim().Replace('/', '\\');
        var parts = normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (part.Trim() == "..")
            {
                return true;
            }
        }

        return false;
    }
}
