namespace SimpleDisk.Core.Duplicates;

/// <summary>
/// Deterministic, explainable policy that selects which copy in a duplicate group should be kept.
/// </summary>
public static class KeeperSuggestionPolicy
{
    private static readonly string[] PreferredFolderKeywords =
    [
        "\\Documents\\", "\\Pictures\\", "\\Photos\\", "\\Videos\\", "\\Music\\", "\\Projects\\", "\\Source\\", "\\Work\\"
    ];

    private static readonly string[] TransientFolderKeywords =
    [
        "\\Downloads\\", "\\Temp\\", "\\Tmp\\", "\\Cache\\", "\\Backup\\", "\\Trash\\"
    ];

    private static readonly string[] CopyNameMarkers =
    [
        " - copy", "_copy", "(1)", "(2)", "(3)", "(copy)", " copy", ".bak", ".old"
    ];

    public static IReadOnlyList<DuplicateFileCandidate> AssignKeeper(IReadOnlyList<DuplicateFileCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
        {
            return [];
        }

        var scored = candidates
            .Select(c => (Candidate: c, Evaluation: EvaluateCandidate(c)))
            .OrderByDescending(x => x.Evaluation.Score)
            .ThenBy(x => x.Candidate.LastModifiedUtc)
            .ThenBy(x => x.Candidate.FullPath.Length)
            .ThenBy(x => x.Candidate.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var winner = scored[0];
        var result = new List<DuplicateFileCandidate>(scored.Count);

        for (var i = 0; i < scored.Count; i++)
        {
            var item = scored[i].Candidate;
            if (i == 0)
            {
                result.Add(item with
                {
                    IsSuggestedKeeper = true,
                    KeeperReason = winner.Evaluation.Reason
                });
            }
            else
            {
                result.Add(item with
                {
                    IsSuggestedKeeper = false,
                    KeeperReason = $"Duplicate of '{winner.Candidate.Name}' in '{winner.Candidate.FolderPath}'."
                });
            }
        }

        return result;
    }

    private static (int Score, string Reason) EvaluateCandidate(DuplicateFileCandidate candidate)
    {
        var score = 0;
        var reasons = new List<string>();
        var normalizedFolder = candidate.FolderPath.Replace('/', '\\') + "\\";

        if (PreferredFolderKeywords.Any(k => normalizedFolder.Contains(k, StringComparison.OrdinalIgnoreCase)))
        {
            score += 50;
            reasons.Add("stored in a primary user folder (e.g. Documents/Pictures)");
        }

        if (TransientFolderKeywords.Any(k => normalizedFolder.Contains(k, StringComparison.OrdinalIgnoreCase)))
        {
            score -= 40;
        }
        else
        {
            score += 15;
            reasons.Add("not in a temporary/downloads folder");
        }

        var hasCopyMarker = CopyNameMarkers.Any(m => candidate.Name.Contains(m, StringComparison.OrdinalIgnoreCase));
        if (!hasCopyMarker)
        {
            score += 30;
            reasons.Add("original filename without copy suffix");
        }
        else
        {
            score -= 25;
        }

        var reasonText = reasons.Count > 0
            ? $"Suggested keeper: {string.Join(", ", reasons)}, and earliest/cleanest path."
            : "Suggested keeper: earliest modification timestamp and shortest folder path.";

        return (score, reasonText);
    }
}

