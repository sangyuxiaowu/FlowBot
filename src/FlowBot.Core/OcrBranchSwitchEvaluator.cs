namespace FlowBot.Core;

public sealed class OcrBranchSelectionResult
{
    public OcrBranchSelectionResult(
        int matchedBranchIndex,
        OcrBranchCase? matchedBranch,
        OcrTextCandidate? matchedCandidate,
        string candidateSummary,
        int overlapThresholdPercent)
    {
        MatchedBranchIndex = matchedBranchIndex;
        MatchedBranch = matchedBranch;
        MatchedCandidate = matchedCandidate;
        CandidateSummary = candidateSummary;
        OverlapThresholdPercent = overlapThresholdPercent;
    }

    public int MatchedBranchIndex { get; }

    public OcrBranchCase? MatchedBranch { get; }

    public OcrTextCandidate? MatchedCandidate { get; }

    public string CandidateSummary { get; }

    public int OverlapThresholdPercent { get; }

    public bool Matched => MatchedBranch is not null && MatchedCandidate is not null;
}

public static class OcrBranchSwitchEvaluator
{
    public static OcrBranchSelectionResult Evaluate(AutomationStep step, IReadOnlyList<OcrTextCandidate> candidates)
    {
        var overlapThresholdPercent = Math.Clamp(step.OverlapThresholdPercent, 0, 100);
        var overlapThresholdRatio = overlapThresholdPercent / 100d;
        var candidateSummary = BuildCandidateSummary(candidates);

        for (var branchIndex = 0; branchIndex < step.OcrBranches.Count; branchIndex++)
        {
            var branch = step.OcrBranches[branchIndex];
            foreach (var candidate in candidates)
            {
                if (!IsTextMatch(candidate.Text, branch.ExpectedText, branch.MatchMode))
                {
                    continue;
                }

                if (!IsRegionMatched(branch.Region, candidate, overlapThresholdRatio))
                {
                    continue;
                }

                return new OcrBranchSelectionResult(branchIndex, branch, candidate, candidateSummary, overlapThresholdPercent);
            }
        }

        return new OcrBranchSelectionResult(-1, null, null, candidateSummary, overlapThresholdPercent);
    }

    private static string BuildCandidateSummary(IReadOnlyList<OcrTextCandidate> candidates)
    {
        if (candidates.Count == 0)
        {
            return "无检测结果";
        }

        return string.Join(" | ", candidates.Take(8).Select(candidate => $"{candidate.Text}@({candidate.CenterX},{candidate.CenterY})"));
    }

    private static bool IsRegionMatched(ScreenRegion region, OcrTextCandidate candidate, double overlapThresholdRatio)
    {
        if (region.Left == 0 && region.Top == 0 && region.Width == 0 && region.Height == 0)
        {
            return true;
        }

        var (candidateLeft, candidateTop, candidateRight, candidateBottom) = GetCandidateBounds(candidate);
        var intersectionLeft = Math.Max(region.Left, candidateLeft);
        var intersectionTop = Math.Max(region.Top, candidateTop);
        var intersectionRight = Math.Min(region.Left + region.Width, candidateRight);
        var intersectionBottom = Math.Min(region.Top + region.Height, candidateBottom);

        var intersectionWidth = Math.Max(0d, intersectionRight - intersectionLeft);
        var intersectionHeight = Math.Max(0d, intersectionBottom - intersectionTop);
        if (intersectionWidth <= 0d || intersectionHeight <= 0d)
        {
            return false;
        }

        var intersectionArea = intersectionWidth * intersectionHeight;
        var candidateArea = Math.Max(1d, (candidateRight - candidateLeft) * (candidateBottom - candidateTop));
        var branchArea = Math.Max(1d, region.Width * region.Height);
        return (intersectionArea / candidateArea) >= overlapThresholdRatio
            || (intersectionArea / branchArea) >= overlapThresholdRatio;
    }

    private static (double Left, double Top, double Right, double Bottom) GetCandidateBounds(OcrTextCandidate candidate)
    {
        if (candidate.QuadPoints.Count == 0)
        {
            return (candidate.CenterX, candidate.CenterY, candidate.CenterX + 1d, candidate.CenterY + 1d);
        }

        var left = candidate.QuadPoints.Min(point => point.X);
        var top = candidate.QuadPoints.Min(point => point.Y);
        var right = candidate.QuadPoints.Max(point => point.X);
        var bottom = candidate.QuadPoints.Max(point => point.Y);
        if (right <= left)
        {
            right = left + 1f;
        }

        if (bottom <= top)
        {
            bottom = top + 1f;
        }

        return (left, top, right, bottom);
    }

    private static bool IsTextMatch(string actualText, string expectedText, TextMatchMode mode)
    {
        if (string.IsNullOrWhiteSpace(actualText) || string.IsNullOrWhiteSpace(expectedText))
        {
            return false;
        }

        var comparison = StringComparison.OrdinalIgnoreCase;
        return mode switch
        {
            TextMatchMode.Equals => string.Equals(actualText, expectedText, comparison),
            TextMatchMode.StartsWith => actualText.StartsWith(expectedText, comparison),
            TextMatchMode.EndsWith => actualText.EndsWith(expectedText, comparison),
            _ => actualText.Contains(expectedText, comparison)
        };
    }
}