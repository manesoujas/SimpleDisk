using System.Globalization;
using System.Net;
using System.Text;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Services;

/// <summary>
/// Exports self-contained offline HTML and CSV storage reports with default %USERPROFILE% path anonymization.
/// Contains zero external URLs, scripts, or network references.
/// </summary>
public sealed class ReportExporter : IReportExporter
{
    public string AnonymizePath(string path, bool enabled = true)
    {
        if (string.IsNullOrWhiteSpace(path) || !enabled)
        {
            return path ?? string.Empty;
        }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            var idx = path.IndexOf(userProfile, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return string.Concat(
                    path.AsSpan(0, idx),
                    "%USERPROFILE%",
                    path.AsSpan(idx + userProfile.Length));
            }
        }

        // Also anonymize arbitrary C:\Users\<Username>\ patterns
        var normalized = path.Replace('/', '\\');
        const string usersPrefix = @":\Users\";
        var usersIdx = normalized.IndexOf(usersPrefix, StringComparison.OrdinalIgnoreCase);
        if (usersIdx >= 1)
        {
            var startOfUser = usersIdx + usersPrefix.Length;
            var nextSlash = normalized.IndexOf('\\', startOfUser);
            if (nextSlash > startOfUser)
            {
                return $"%USERPROFILE%{normalized[nextSlash..]}";
            }

            return "%USERPROFILE%";
        }

        return path;
    }

    public string GenerateHtmlReport(
        ScanSession session,
        StorageAnalysisResult analysis,
        DuplicateScanResult? duplicates,
        IReadOnlyList<Recommendation> recommendations,
        IReadOnlyList<CleanupOperationRecord> cleanupHistory,
        bool anonymizeUserPaths = true)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(recommendations);
        ArgumentNullException.ThrowIfNull(cleanupHistory);

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"en\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\" />");
        sb.AppendLine("  <title>SimpleDisk Storage Report</title>");
        sb.AppendLine("  <style>");
        sb.AppendLine("    body { background: #16181D; color: #E8EAED; font-family: 'Segoe UI Variable Text', 'Segoe UI', sans-serif; margin: 32px; }");
        sb.AppendLine("    .card { background: #21252C; border: 1px solid #2E333D; border-radius: 12px; padding: 24px; margin-bottom: 24px; }");
        sb.AppendLine("    h1, h2 { margin-top: 0; color: #E8EAED; }");
        sb.AppendLine("    .muted { color: #9AA0AB; font-size: 13px; }");
        sb.AppendLine("    table { width: 100%; border-collapse: collapse; margin-top: 12px; }");
        sb.AppendLine("    th, td { text-align: left; padding: 8px 12px; border-bottom: 1px solid #2E333D; font-size: 14px; }");
        sb.AppendLine("    th { color: #9AA0AB; font-weight: 600; }");
        sb.AppendLine("    .safe { color: #34D399; } .review { color: #FBBF24; } .danger { color: #F87171; }");
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");

        sb.AppendLine("  <div class=\"card\">");
        sb.AppendLine("    <h1>SimpleDisk Offline Storage Report</h1>");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    <p class=\"muted\">Generated locally on {DateTime.Now:yyyy-MM-dd HH:mm:ss} • Drive: {HtmlEncode(session.Drive.DisplayName)} (Volume ID: {HtmlEncode(session.Drive.VolumeId)}, {HtmlEncode(session.Drive.FileSystem)})</p>");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    <p>Total Scanned: <strong>{ByteSizeFormatter.Format(analysis.TotalScannedBytes)}</strong> across <strong>{analysis.TotalScannedFiles:N0}</strong> files and <strong>{analysis.TotalScannedFolders:N0}</strong> folders.</p>");
        sb.AppendLine("  </div>");

        // Categories
        sb.AppendLine("  <div class=\"card\">");
        sb.AppendLine("    <h2>Usage by Category</h2>");
        sb.AppendLine("    <table><thead><tr><th>Category</th><th>Files</th><th>Total Size</th><th>Share</th></tr></thead><tbody>");
        foreach (var cat in analysis.CategoryUsages)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"      <tr><td>{HtmlEncode(cat.DisplayName)}</td><td>{cat.FileCount:N0}</td><td>{ByteSizeFormatter.Format(cat.TotalBytes)}</td><td>{cat.PercentageOfTotal:F1}%</td></tr>");
        }
        sb.AppendLine("    </tbody></table>");
        sb.AppendLine("  </div>");

        // Top Folders
        sb.AppendLine("  <div class=\"card\">");
        sb.AppendLine("    <h2>Top Folders</h2>");
        sb.AppendLine("    <table><thead><tr><th>Folder</th><th>Path</th><th>Files</th><th>Size</th></tr></thead><tbody>");
        foreach (var folder in analysis.TopFolders)
        {
            var safePath = HtmlEncode(AnonymizePath(folder.FullPath, anonymizeUserPaths));
            sb.AppendLine(CultureInfo.InvariantCulture, $"      <tr><td>{HtmlEncode(folder.FolderName)}</td><td>{safePath}</td><td>{folder.TotalFileCount:N0}</td><td>{ByteSizeFormatter.Format(folder.TotalBytes)}</td></tr>");
        }
        sb.AppendLine("    </tbody></table>");
        sb.AppendLine("  </div>");

        // Largest Files
        sb.AppendLine("  <div class=\"card\">");
        sb.AppendLine("    <h2>Largest Files (Top 25)</h2>");
        sb.AppendLine("    <table><thead><tr><th>File Name</th><th>Folder</th><th>Category</th><th>Size</th></tr></thead><tbody>");
        foreach (var file in analysis.LargestFiles.Take(25))
        {
            var safeFolder = HtmlEncode(AnonymizePath(file.FolderPath, anonymizeUserPaths));
            sb.AppendLine(CultureInfo.InvariantCulture, $"      <tr><td>{HtmlEncode(file.Name)}</td><td>{safeFolder}</td><td>{HtmlEncode(file.CategoryDisplayName)}</td><td>{ByteSizeFormatter.Format(file.SizeBytes)}</td></tr>");
        }
        sb.AppendLine("    </tbody></table>");
        sb.AppendLine("  </div>");

        // Duplicates Summary
        sb.AppendLine("  <div class=\"card\">");
        sb.AppendLine("    <h2>Exact Duplicate Summary</h2>");
        if (duplicates is null || duplicates.Groups.Count == 0)
        {
            sb.AppendLine("    <p class=\"muted\">No duplicate scan results recorded for this session.</p>");
        }
        else
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"    <p>Groups: <strong>{duplicates.Groups.Count:N0}</strong> • Redundant Files: <strong>{duplicates.TotalDuplicateFiles:N0}</strong> • Reclaimable Space: <strong>{ByteSizeFormatter.Format(duplicates.TotalReclaimableBytes)}</strong></p>");
        }
        sb.AppendLine("  </div>");

        // Recommendations Summary
        sb.AppendLine("  <div class=\"card\">");
        sb.AppendLine("    <h2>Cleanup Recommendations</h2>");
        sb.AppendLine("    <table><thead><tr><th>Recommendation</th><th>Risk</th><th>Files</th><th>Reclaimable</th><th>Reason</th></tr></thead><tbody>");
        foreach (var rec in recommendations)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"      <tr><td>{HtmlEncode(rec.Title)}</td><td>{rec.Risk}</td><td>{rec.Files.Count:N0}</td><td>{ByteSizeFormatter.Format(rec.TotalBytes)}</td><td>{HtmlEncode(rec.Reason)}</td></tr>");
        }
        sb.AppendLine("    </tbody></table>");
        sb.AppendLine("  </div>");

        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    public string GenerateCsvReport(
        StorageAnalysisResult analysis,
        DuplicateScanResult? duplicates,
        IReadOnlyList<Recommendation> recommendations,
        bool anonymizeUserPaths = true)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(recommendations);

        var sb = new StringBuilder();
        sb.AppendLine("Section,Name,Path,CategoryOrRisk,SizeBytes,FormattedSize,Notes");

        foreach (var file in analysis.LargestFiles.Take(100))
        {
            var safePath = EscapeCsv(AnonymizePath(file.FullPath, anonymizeUserPaths));
            sb.AppendLine(CultureInfo.InvariantCulture, $"LargeFile,{EscapeCsv(file.Name)},{safePath},{EscapeCsv(file.CategoryDisplayName)},{file.SizeBytes},{EscapeCsv(ByteSizeFormatter.Format(file.SizeBytes))},AgeDays={file.AgeDays}");
        }

        if (duplicates is not null)
        {
            foreach (var group in duplicates.Groups)
            {
                foreach (var file in group.Files)
                {
                    var safePath = EscapeCsv(AnonymizePath(file.FullPath, anonymizeUserPaths));
                    var role = file.IsSuggestedKeeper ? "SuggestedKeeper" : "DuplicateCopy";
                    sb.AppendLine(CultureInfo.InvariantCulture, $"Duplicate,{EscapeCsv(file.Name)},{safePath},{role},{file.SizeBytes},{EscapeCsv(ByteSizeFormatter.Format(file.SizeBytes))},{EscapeCsv(group.HashHex[..Math.Min(16, group.HashHex.Length)])}");
                }
            }
        }

        foreach (var rec in recommendations)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"Recommendation,{EscapeCsv(rec.Title)},{EscapeCsv(rec.RuleId)},{rec.Risk},{rec.TotalBytes},{EscapeCsv(ByteSizeFormatter.Format(rec.TotalBytes))},{EscapeCsv(rec.Reason)}");
        }

        return sb.ToString();
    }

    private static string HtmlEncode(string value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        var escaped = value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }
}

