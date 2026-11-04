namespace SimpleDisk.Core.Policies;

/// <summary>
/// Default implementation of <see cref="IProtectedPathPolicy"/> enforcing non-negotiable Windows safety rules.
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
        "Program Files",
        "Program Files (x86)",
        "System Volume Information",
        "$Recycle.Bin",
        "Recovery",
        "Boot",
        "EFI",
        "PerfLogs"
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

        var normalized = NormalizePath(path);
        var segments = normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0)
        {
            reason = "Root or invalid path is protected.";
            return true;
        }

        // Drive root itself (e.g., "C:")
        if (segments.Length == 1 && segments[0].EndsWith(':'))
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
                string.Equals(segment, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
            {
                reason = $"System metadata folder '{segment}' is strictly protected.";
                return true;
            }
        }

        if (segments.Length >= 2 && segments[0].EndsWith(':'))
        {
            var topFolder = segments[1];

            if (ProtectedRootFolderNames.Contains(topFolder))
            {
                reason = $"Protected operating system or application directory '{topFolder}'.";
                return true;
            }

            // ProgramData root and critical system areas
            if (string.Equals(topFolder, "ProgramData", StringComparison.OrdinalIgnoreCase))
            {
                if (segments.Length == 2)
                {
                    reason = "ProgramData root directory is protected.";
                    return true;
                }

                if (segments.Length >= 3 &&
                    (string.Equals(segments[2], "Microsoft", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(segments[2], "Package Cache", StringComparison.OrdinalIgnoreCase)))
                {
                    reason = "ProgramData system component directory is protected.";
                    return true;
                }
            }

            // Users root, User profile root, and AppData structural roots
            if (string.Equals(topFolder, "Users", StringComparison.OrdinalIgnoreCase))
            {
                // C:\Users
                if (segments.Length == 2)
                {
                    reason = "Users root directory is protected.";
                    return true;
                }

                // C:\Users\<Username>
                if (segments.Length == 3)
                {
                    reason = "User profile root directory is protected.";
                    return true;
                }

                // C:\Users\<Username>\AppData and its immediate Local/LocalLow/Roaming roots
                if (segments.Length >= 4 && string.Equals(segments[3], "AppData", StringComparison.OrdinalIgnoreCase))
                {
                    if (segments.Length == 4)
                    {
                        reason = "AppData root directory is protected.";
                        return true;
                    }

                    if (segments.Length == 5 && AppDataSubRoots.Contains(segments[4]))
                    {
                        reason = $"AppData\\{segments[4]} root directory is protected.";
                        return true;
                    }
                }
            }
        }

        reason = null;
        return false;
    }

    private static string NormalizePath(string rawPath)
    {
        var trimmed = rawPath.Trim().Replace('/', '\\');
        if (trimmed.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            trimmed = trimmed[4..];
        }

        while (trimmed.Length > 3 && trimmed.EndsWith('\\'))
        {
            trimmed = trimmed[..^1];
        }

        return trimmed;
    }
}

