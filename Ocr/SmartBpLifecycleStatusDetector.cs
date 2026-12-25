// Original GPL-3.0 pure text detectors and contracts; WPF/OpenCV dependencies removed.
using System.Text;
using System.Text.RegularExpressions;
namespace NeoBPSys.AwAUI.Ocr;
public sealed class SmartBpLifecycleStatusDetector
{
    private const double WeakThreshold = .65;

    /// <inheritdoc />
    public SmartBpLifecycleStatusResult Detect(IReadOnlyList<OcrTextLine> lines)
    {
        var rawLines = lines.Select(line => line.Text).Where(text => !string.IsNullOrWhiteSpace(text)).ToArray();
        var evidence = string.Join(" / ", rawLines);
        var normalized = string.Concat(rawLines.Select(SmartBpOcrTextResolver.NormalizeForMatch));
        var hasDestination = BestSubstringSimilarity(normalized, "前往") >= .5;
        var matches = Candidates.Select(candidate =>
        {
            var phraseScore = BestSubstringSimilarity(normalized, candidate.Status);
            var keywordHits = candidate.Tokens.Count(token =>
                BestSubstringSimilarity(normalized, token) >= (token.Length <= 2 ? .5 : .67));
            var coverage = (double)keywordHits / candidate.Tokens.Length;
            var score = phraseScore * .72 + coverage * .28 + (hasDestination ? .03 : 0);
            return new { Candidate = candidate, PhraseScore = phraseScore, Coverage = coverage, Score = Math.Min(1, score) };
        }).OrderByDescending(match => match.Score).First();

        var recognized = matches.Score >= WeakThreshold && matches.Coverage >= .5;
        var status = recognized ? matches.Candidate.Status : "未知";
        var category = recognized ? matches.Candidate.Category : SmartBpLifecycleCategory.Unknown;
        var reason = $"phrase similarity={matches.PhraseScore:0.00} + keyword coverage={matches.Coverage:0.00}";
        var diagnostics = new[]
        {
            $"TopCenterStatus raw=\"{evidence}\"",
            $"normalized=\"{normalized}\"",
            $"best_match=\"{matches.Candidate.Status}\" score={matches.Score:0.00} category={category} reason=\"{reason}\""
        };
        return new SmartBpLifecycleStatusResult
        {
            IsRecognized = recognized,
            Status = status,
            Category = category,
            Score = matches.Score,
            Evidence = evidence,
            NormalizedText = normalized,
            HasDestinationEvidence = hasDestination,
            Diagnostics = diagnostics
        };
    }

    private static readonly (string Status, SmartBpLifecycleCategory Category, string[] Tokens)[] Candidates =
    [
        ("阵营选择中", SmartBpLifecycleCategory.CharacterBpActive, ["阵营", "选择"]),
        ("求生者天赋特质调整", SmartBpLifecycleCategory.SurvivorTalentAdjust, ["求生者", "天赋", "特质", "调整"]),
        ("监管者天赋特质调整", SmartBpLifecycleCategory.HunterTalentAdjust, ["监管者", "天赋", "特质", "调整"]),
        ("即将进入区域选择", SmartBpLifecycleCategory.TransitionToAreaSelection, ["即将", "进入", "区域", "选择"])
    ];

    private static double BestSubstringSimilarity(string text, string candidate)
    {
        text = SmartBpOcrTextResolver.NormalizeForMatch(text);
        candidate = SmartBpOcrTextResolver.NormalizeForMatch(candidate);
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(candidate)) return 0;
        if (text.Contains(candidate, StringComparison.Ordinal)) return 1;
        var best = 0d;
        var minLength = Math.Max(1, candidate.Length - 2);
        var maxLength = Math.Min(text.Length, candidate.Length + 2);
        for (var length = minLength; length <= maxLength; length++)
        for (var start = 0; start + length <= text.Length; start++)
        {
            var distance = EditDistance(text.AsSpan(start, length), candidate.AsSpan());
            best = Math.Max(best, 1d - (double)distance / Math.Max(length, candidate.Length));
        }
        return best;
    }

    private static int EditDistance(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var previous = Enumerable.Range(0, right.Length + 1).ToArray();
        var current = new int[right.Length + 1];
        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[right.Length];
    }
}

public static class SmartBpPostBpStatusDetector
{
    /// <summary>
    /// 从 OCR 文本行中检测角色 BP 后状态。
    /// </summary>
    /// <param name="lines">待检测的 OCR 文本行。</param>
    /// <returns>检测结果。</returns>
    public static SmartBpPostBpStatusResult Detect(IReadOnlyList<OcrTextLine> lines)
    {
        var rawLines = lines.Select(line => line.Text).Where(text => !string.IsNullOrWhiteSpace(text)).ToArray();
        var evidence = string.Join(" / ", rawLines);
        var normalizedLines = rawLines.Select(SmartBpOcrTextResolver.NormalizeForMatch).Where(text => text.Length > 0).ToArray();
        var combined = string.Concat(normalizedLines);
        var auxiliary = new List<string>();
        var hasRemainingSeconds = ContainsFuzzy(combined, "剩余", .5) && combined.Contains('秒');
        if (hasRemainingSeconds) auxiliary.Add("剩余秒");
        var hasGoTo = ContainsFuzzy(combined, "前往", .5);
        var hasBracketedDestination = rawLines.Any(line => Regex.IsMatch(
            line.Normalize(NormalizationForm.FormKC),
            @"[【\[（(《<].+?[】\]）)》>]",
            RegexOptions.CultureInvariant));
        if (hasGoTo && hasBracketedDestination) auxiliary.Add("前往地图");

        var titleMatch = PrimaryTitles
            .Select(candidate => new
            {
                Candidate = candidate,
                Exact = combined.Contains(candidate.Phase, StringComparison.Ordinal),
                TokenMatch = candidate.Tokens.All(token => combined.Contains(token, StringComparison.Ordinal)),
                Similarity = BestSubstringSimilarity(combined, candidate.Phase)
            })
            .Where(match => match.Exact || match.TokenMatch || match.Similarity >= .75)
            .OrderByDescending(match => match.Exact)
            .ThenByDescending(match => match.TokenMatch)
            .ThenByDescending(match => match.Similarity)
            .FirstOrDefault();
        if (titleMatch != null)
        {
            var score = titleMatch.Exact ? 1 : titleMatch.TokenMatch ? .9 : titleMatch.Similarity;
            if (auxiliary.Count > 0)
                score = Math.Min(1, score + .03 * auxiliary.Count);
            var matchMode = titleMatch.Exact ? "exact" : titleMatch.TokenMatch ? "keywords" : "edit-distance";
            return Match(titleMatch.Candidate.Phase, titleMatch.Candidate.Scene, $"{matchMode} title anchor", evidence, combined, auxiliary, score);
        }

        if (hasRemainingSeconds && hasGoTo && hasBracketedDestination)
            return Match("等待游戏开始", SmartBpRecognitionScene.WaitingGameStart,
                "combined auxiliary countdown and destination anchors", evidence, combined, auxiliary, .7);

        return new SmartBpPostBpStatusResult
        {
            Evidence = evidence,
            NormalizedText = combined,
            AuxiliaryEvidence = auxiliary
        };
    }

    private static readonly (string Phase, SmartBpRecognitionScene Scene, string[] Tokens)[] PrimaryTitles =
    [
        ("求生者选择区域中", SmartBpRecognitionScene.AreaSelectionSurvivor, ["求生者", "选择", "区域"]),
        ("监管者选择区域中", SmartBpRecognitionScene.AreaSelectionHunter, ["监管者", "选择", "区域"]),
        ("等待游戏开始", SmartBpRecognitionScene.WaitingGameStart, ["等待", "游戏", "开始"])
    ];

    private static SmartBpPostBpStatusResult Match(
        string phase,
        SmartBpRecognitionScene scene,
        string reason,
        string evidence,
        string normalized,
        IReadOnlyList<string> auxiliary,
        double score) =>
        new()
        {
            IsPostBp = true,
            Phase = phase,
            Scene = scene,
            Reason = reason,
            Evidence = evidence,
            NormalizedText = normalized,
            AuxiliaryEvidence = auxiliary,
            Score = score
        };

    private static bool ContainsFuzzy(string text, string candidate, double threshold) =>
        BestSubstringSimilarity(text, SmartBpOcrTextResolver.NormalizeForMatch(candidate)) >= threshold;

    private static double BestSubstringSimilarity(string text, string candidate)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(candidate)) return 0;
        if (text.Contains(candidate, StringComparison.Ordinal)) return 1;
        var best = 0d;
        var minLength = Math.Max(1, candidate.Length - 1);
        var maxLength = Math.Min(text.Length, candidate.Length + 1);
        for (var length = minLength; length <= maxLength; length++)
        for (var start = 0; start + length <= text.Length; start++)
        {
            var distance = EditDistance(text.AsSpan(start, length), candidate.AsSpan());
            best = Math.Max(best, 1d - (double)distance / Math.Max(length, candidate.Length));
        }
        return best;
    }

    private static int EditDistance(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var previous = Enumerable.Range(0, right.Length + 1).ToArray();
        var current = new int[right.Length + 1];
        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[right.Length];
    }
}

public enum SmartBpRecognitionScene
{
    Unknown, Lobby, RulesDialog, BanPickOrderDialog, Transition, CharacterBp,
    SurvivorTalent, HunterTalent, TalentLocked, AreaSelectionSurvivor,
    AreaSelectionHunter, WaitingGameStart, Loading, InGame, OutOfBp
}

public enum SmartBpLifecycleCategory
{
    /// <summary>生命周期状态无法可靠识别。</summary>
    Unknown,
    /// <summary>角色禁选正在进行。</summary>
    CharacterBpActive,
    /// <summary>求生者正在调整天赋和特质。</summary>
    SurvivorTalentAdjust,
    /// <summary>监管者正在调整天赋和特质。</summary>
    HunterTalentAdjust,
    /// <summary>角色 BP 正在转入区域选择。</summary>
    TransitionToAreaSelection
}

public sealed class SmartBpLifecycleStatusResult
{
    /// <summary>获取最佳候选是否达到弱识别阈值。</summary>
    public bool IsRecognized { get; init; }
    /// <summary>获取匹配到的规范状态。</summary>
    public string Status { get; init; } = "未知";
    /// <summary>获取匹配到的生命周期分类。</summary>
    public SmartBpLifecycleCategory Category { get; init; }
    /// <summary>获取加权模糊匹配分数。</summary>
    public double Score { get; init; }
    /// <summary>获取原始 OCR 证据。</summary>
    public string Evidence { get; init; } = "";
    /// <summary>获取归一化后的 OCR 文本。</summary>
    public string NormalizedText { get; init; } = "";
    /// <summary>获取是否发现辅助去向行。</summary>
    public bool HasDestinationEvidence { get; init; }
    /// <summary>获取检测器诊断信息。</summary>
    public IReadOnlyList<string> Diagnostics { get; init; } = [];
}

public sealed class SmartBpPostBpStatusResult
{
    /// <summary>获取证据是否指向 BP 后场景。</summary>
    public bool IsPostBp { get; init; }
    /// <summary>获取归一化阶段。</summary>
    public string Phase { get; init; } = "未知";
    /// <summary>获取归一化场景。</summary>
    public SmartBpRecognitionScene Scene { get; init; } = SmartBpRecognitionScene.Unknown;
    /// <summary>获取检测原因。</summary>
    public string Reason { get; init; } = "";
    /// <summary>获取来源证据。</summary>
    public string Evidence { get; init; } = "";
    /// <summary>获取模糊匹配分数。</summary>
    public double Score { get; init; }
    /// <summary>获取用于匹配的归一化 OCR 文本。</summary>
    public string NormalizedText { get; init; } = "";
    /// <summary>获取状态裁剪图中发现的辅助证据标签。</summary>
    public IReadOnlyList<string> AuxiliaryEvidence { get; init; } = [];
}

