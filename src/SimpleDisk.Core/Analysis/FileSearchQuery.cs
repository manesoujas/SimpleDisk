using System.Globalization;
using SimpleDisk.Core.Enums;

namespace SimpleDisk.Core.Analysis;

/// <summary>
/// Sort order for instant in-memory file search results.
/// </summary>
public enum FileSearchSortOrder
{
    SizeDescending = 0,
    ModifiedDescending = 1,
    NameAscending = 2
}

/// <summary>
/// Parsed representation of an instant file search query supporting plain terms, wildcards,
/// extension filters (<c>ext:mp4,mkv</c>), size filters (<c>&gt;500MB</c>, <c>100MB..2GB</c>),
/// category filters (<c>cat:video</c>), and age filters (<c>older:180d</c>, <c>newer:7d</c>).
/// </summary>
public sealed class FileSearchQuery
{
    private FileSearchQuery(
        string rawQuery,
        IReadOnlyList<string> textTerms,
        IReadOnlyList<string> wildcardPatterns,
        HashSet<string> extensions,
        HashSet<FileCategory> categories,
        long? minSizeBytes,
        long? maxSizeBytes,
        TimeSpan? olderThan,
        TimeSpan? newerThan)
    {
        RawQuery = rawQuery;
        TextTerms = textTerms;
        WildcardPatterns = wildcardPatterns;
        Extensions = extensions;
        Categories = categories;
        MinSizeBytes = minSizeBytes;
        MaxSizeBytes = maxSizeBytes;
        OlderThan = olderThan;
        NewerThan = newerThan;
    }

    public string RawQuery { get; }

    public IReadOnlyList<string> TextTerms { get; }

    public IReadOnlyList<string> WildcardPatterns { get; }

    public IReadOnlySet<string> Extensions { get; }

    public IReadOnlySet<FileCategory> Categories { get; }

    public long? MinSizeBytes { get; }

    public long? MaxSizeBytes { get; }

    public TimeSpan? OlderThan { get; }

    public TimeSpan? NewerThan { get; }

    public bool IsEmpty =>
        TextTerms.Count == 0 &&
        WildcardPatterns.Count == 0 &&
        Extensions.Count == 0 &&
        Categories.Count == 0 &&
        !MinSizeBytes.HasValue &&
        !MaxSizeBytes.HasValue &&
        !OlderThan.HasValue &&
        !NewerThan.HasValue;

    public static FileSearchQuery Parse(string? rawQuery)
    {
        var input = rawQuery?.Trim() ?? string.Empty;
        var textTerms = new List<string>();
        var wildcards = new List<string>();
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var categories = new HashSet<FileCategory>();
        long? minSize = null;
        long? maxSize = null;
        TimeSpan? olderThan = null;
        TimeSpan? newerThan = null;

        foreach (var token in Tokenize(input))
        {
            if (token.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
            {
                var list = token[4..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var ext in list)
                {
                    var normalized = ext.StartsWith('.') ? ext : "." + ext;
                    extensions.Add(normalized);
                }

                continue;
            }

            if (token.StartsWith("cat:", StringComparison.OrdinalIgnoreCase))
            {
                var list = token[4..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var catToken in list)
                {
                    if (TryParseCategory(catToken, out var parsedCategory))
                    {
                        categories.Add(parsedCategory);
                    }
                }

                continue;
            }

            if (token.StartsWith("older:", StringComparison.OrdinalIgnoreCase) &&
                TryParseDuration(token[6..], out var olderDuration))
            {
                olderThan = olderDuration;
                continue;
            }

            if (token.StartsWith("newer:", StringComparison.OrdinalIgnoreCase) &&
                TryParseDuration(token[6..], out var newerDuration))
            {
                newerThan = newerDuration;
                continue;
            }

            if (TryParseSizeRange(token, out var rangeMin, out var rangeMax))
            {
                minSize = rangeMin.HasValue ? Math.Max(minSize ?? 0L, rangeMin.Value) : minSize;
                maxSize = rangeMax.HasValue ? Math.Min(maxSize ?? long.MaxValue, rangeMax.Value) : maxSize;
                continue;
            }

            if (token.Contains('*', StringComparison.Ordinal) || token.Contains('?', StringComparison.Ordinal))
            {
                wildcards.Add(token);
            }
            else
            {
                textTerms.Add(token);
            }
        }

        return new FileSearchQuery(
            input,
            textTerms,
            wildcards,
            extensions,
            categories,
            minSize,
            maxSize,
            olderThan,
            newerThan);
    }

    public bool Matches(
        string fileName,
        string folderPath,
        string extension,
        long sizeBytes,
        FileCategory category,
        DateTime lastModifiedUtc,
        DateTime referenceTimeUtc)
    {
        if (MinSizeBytes.HasValue && sizeBytes < MinSizeBytes.Value)
        {
            return false;
        }

        if (MaxSizeBytes.HasValue && sizeBytes > MaxSizeBytes.Value)
        {
            return false;
        }

        if (Extensions.Count > 0 && !Extensions.Contains(extension))
        {
            return false;
        }

        if (Categories.Count > 0 && !Categories.Contains(category))
        {
            return false;
        }

        if (OlderThan.HasValue)
        {
            var cutoff = referenceTimeUtc - OlderThan.Value;
            if (lastModifiedUtc > cutoff)
            {
                return false;
            }
        }

        if (NewerThan.HasValue)
        {
            var cutoff = referenceTimeUtc - NewerThan.Value;
            if (lastModifiedUtc < cutoff)
            {
                return false;
            }
        }

        for (var i = 0; i < WildcardPatterns.Count; i++)
        {
            if (!MatchesWildcard(fileName, WildcardPatterns[i]))
            {
                return false;
            }
        }

        for (var i = 0; i < TextTerms.Count; i++)
        {
            var term = TextTerms[i];
            if (!fileName.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                !folderPath.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Linear-time case-insensitive wildcard matcher supporting <c>*</c> and <c>?</c> without regex backtracking.
    /// </summary>
    public static bool MatchesWildcard(ReadOnlySpan<char> text, ReadOnlySpan<char> pattern)
    {
        var t = 0;
        var p = 0;
        var starIdx = -1;
        var matchIdx = 0;

        while (t < text.Length)
        {
            if (p < pattern.Length &&
                (pattern[p] == '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(text[t])))
            {
                t++;
                p++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                starIdx = p;
                matchIdx = t;
                p++;
            }
            else if (starIdx != -1)
            {
                p = starIdx + 1;
                matchIdx++;
                t = matchIdx;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }

    private static IEnumerable<string> Tokenize(string input)
    {
        var i = 0;
        while (i < input.Length)
        {
            while (i < input.Length && char.IsWhiteSpace(input[i]))
            {
                i++;
            }

            if (i >= input.Length)
            {
                break;
            }

            if (input[i] == '"')
            {
                var start = ++i;
                while (i < input.Length && input[i] != '"')
                {
                    i++;
                }

                var quoted = input[start..i].Trim();
                if (i < input.Length && input[i] == '"')
                {
                    i++;
                }

                if (quoted.Length > 0)
                {
                    yield return quoted;
                }
            }
            else
            {
                var start = i;
                while (i < input.Length && !char.IsWhiteSpace(input[i]))
                {
                    i++;
                }

                yield return input[start..i];
            }
        }
    }

    private static bool TryParseSizeRange(string token, out long? minBytes, out long? maxBytes)
    {
        minBytes = null;
        maxBytes = null;

        var rangeIndex = token.IndexOf("..", StringComparison.Ordinal);
        if (rangeIndex > 0)
        {
            var left = token[..rangeIndex];
            var right = token[(rangeIndex + 2)..];
            if (TryParseByteSize(left, out var low) && TryParseByteSize(right, out var high))
            {
                minBytes = Math.Min(low, high);
                maxBytes = Math.Max(low, high);
                return true;
            }

            return false;
        }

        if (token.StartsWith(">=", StringComparison.Ordinal) && TryParseByteSize(token[2..], out var gte))
        {
            minBytes = gte;
            return true;
        }

        if (token.StartsWith('>') && TryParseByteSize(token[1..], out var gt))
        {
            minBytes = gt < long.MaxValue ? gt + 1 : gt;
            return true;
        }

        if (token.StartsWith("<=", StringComparison.Ordinal) && TryParseByteSize(token[2..], out var lte))
        {
            maxBytes = lte;
            return true;
        }

        if (token.StartsWith('<') && TryParseByteSize(token[1..], out var lt))
        {
            maxBytes = Math.Max(0L, lt - 1);
            return true;
        }

        return false;
    }

    private static bool TryParseByteSize(string raw, out long bytes)
    {
        bytes = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        var unitStart = 0;
        while (unitStart < trimmed.Length && (char.IsDigit(trimmed[unitStart]) || trimmed[unitStart] == '.'))
        {
            unitStart++;
        }

        if (unitStart == 0)
        {
            return false;
        }

        if (!double.TryParse(trimmed[..unitStart], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            value < 0 || double.IsNaN(value) || double.IsInfinity(value))
        {
            return false;
        }

        var unit = trimmed[unitStart..].Trim().ToUpperInvariant();
        var multiplier = unit switch
        {
            "" or "B" => 1.0,
            "K" or "KB" => 1024.0,
            "M" or "MB" => 1024.0 * 1024.0,
            "G" or "GB" => 1024.0 * 1024.0 * 1024.0,
            "T" or "TB" => 1024.0 * 1024.0 * 1024.0 * 1024.0,
            _ => -1.0
        };

        if (multiplier < 0)
        {
            return false;
        }

        var product = value * multiplier;
        if (product >= long.MaxValue)
        {
            bytes = long.MaxValue;
            return true;
        }

        bytes = (long)Math.Round(product);
        return true;
    }

    private static bool TryParseDuration(string raw, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(raw) || raw.Length < 2)
        {
            return false;
        }

        var suffix = char.ToLowerInvariant(raw[^1]);
        if (!int.TryParse(raw[..^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            return false;
        }

        duration = suffix switch
        {
            'd' => TimeSpan.FromDays(amount),
            'w' => TimeSpan.FromDays(amount * 7),
            'm' => TimeSpan.FromDays(amount * 30),
            'y' => TimeSpan.FromDays(amount * 365),
            _ => TimeSpan.Zero
        };

        return duration > TimeSpan.Zero;
    }

    private static bool TryParseCategory(string raw, out FileCategory category)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "video" or "videos":
                category = FileCategory.Video;
                return true;
            case "image" or "images" or "photo" or "photos":
                category = FileCategory.Images;
                return true;
            case "doc" or "docs" or "document" or "documents":
                category = FileCategory.Documents;
                return true;
            case "archive" or "archives" or "zip":
                category = FileCategory.Archives;
                return true;
            case "installer" or "installers" or "app" or "apps":
                category = FileCategory.Installers;
                return true;
            case "audio" or "music":
                category = FileCategory.Audio;
                return true;
            case "code" or "dev" or "codedev":
                category = FileCategory.CodeDev;
                return true;
            case "db" or "database" or "databases" or "vm" or "vhdx":
                category = FileCategory.DatabasesVirtualDisks;
                return true;
            case "other":
                category = FileCategory.SystemOther;
                return true;
            default:
                return Enum.TryParse(raw, ignoreCase: true, out category);
        }
    }
}
