using F23.StringSimilarity;
using hyjiacan.py4n;
using neo_bpsys_wpf.Core.Abstractions.Services;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Events;
using neo_bpsys_wpf.Core.Models;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace neo_bpsys_wpf.Core.Services;

/// <summary>
/// 角色选择服务的默认实现。
/// </summary>
public partial class PortableCharacterSelectionService(PortableSharedDataService sharedDataService, ICharacterTransitionQueue? characterTransitionQueue = null, Action<Action>? dispatch = null) : ICharacterSelectionService
{
    private const double CharacterMatchThreshold = 0.70;
    private const double SafeFuzzyThreshold = 0.88;
    private const double ClearFuzzyGap = 0.08;
    private readonly JaroWinkler _characterSimilarity = new();
    private readonly Action<Action> _dispatch = dispatch ?? (action => action());
    /// <inheritdoc/>
    public BpSlotCommitStateSnapshot GetCurrentBpSlotCommitState() =>
        sharedDataService.CurrentGame.BpSlotCommitState.CreateSnapshot();

    /// <inheritdoc/>
    public CharacterResolveResult ResolveCharacterDetailed(string text, Camp camp)
    {
        var rawText = text ?? string.Empty;
        var normalizedText = NormalizeCharacterName(rawText);
        if (string.IsNullOrEmpty(normalizedText))
            return Unresolved(rawText, camp, 0, "unresolved", "empty text");

        var candidates = GetCandidates(camp).ToArray();
        if (candidates.Length == 0)
            return Unresolved(rawText, camp, 0, "unresolved", "no candidates in camp");

        var exact = candidates.Where(candidate => string.Equals(candidate.Name, rawText.Trim(), StringComparison.Ordinal)).ToArray();
        if (exact.Length == 1)
            return Resolved(rawText, camp, exact[0], 1, "exact", true, "exact camp-scoped match");
        if (exact.Length > 1)
            return Ambiguous(rawText, camp, 1, "exact", exact.Select(item => item.Name));

        var normalizedExact = candidates.Where(candidate => candidate.Normalized == normalizedText).ToArray();
        if (normalizedExact.Length == 1)
            return Resolved(rawText, camp, normalizedExact[0], 1, "normalized-exact", true, "normalized exact camp-scoped match");
        if (normalizedExact.Length > 1)
            return Ambiguous(rawText, camp, 1, "normalized-exact", normalizedExact.Select(item => item.Name));

        var oppositeCamp = camp == Camp.Sur ? Camp.Hun : Camp.Sur;
        var oppositeExact = GetCandidates(oppositeCamp)
            .Where(candidate => string.Equals(candidate.Name, rawText.Trim(), StringComparison.Ordinal))
            .ToArray();
        if (oppositeExact.Length > 0)
            return Unresolved(rawText, camp, 1, "opposite-camp-exact-veto",
                $"opposite-camp exact-name veto: {rawText.Trim()} is canonical in {oppositeCamp}");

        var aliases = candidates.Where(candidate => CandidateAliases(candidate.Character).Contains(normalizedText)).ToArray();
        if (aliases.Length == 1)
            return Resolved(rawText, camp, aliases[0], 1, "alias-exact", true, "unique localized name/pinyin/abbreviation");
        if (aliases.Length > 1)
            return Ambiguous(rawText, camp, 1, "alias-exact", aliases.Select(item => item.Name));

        if(GetCandidates(oppositeCamp).Any(candidate=>CandidateAliases(candidate.Character).Contains(normalizedText)))
            return Unresolved(rawText,camp,1,"opposite-camp-alias-veto","opposite camp localized alias");

        var contains = candidates
            .Where(candidate =>
                normalizedText.Length >= 2 &&
                candidate.Normalized.Length >= 2 &&
                (normalizedText.Contains(candidate.Normalized, StringComparison.Ordinal) ||
                 candidate.Normalized.Contains(normalizedText, StringComparison.Ordinal)))
            .ToArray();
        if (contains.Length == 1)
            return Resolved(rawText, camp, contains[0], .95, "contains", true, "unique contains camp-scoped match");
        if (contains.Length > 1)
            return Ambiguous(rawText, camp, .95, "ambiguous", contains.Select(item => item.Name));

        var shortCorrection = FindShortNameCorrection(candidates, normalizedText);
        if (shortCorrection.Length == 1)
            return Resolved(rawText, camp, shortCorrection[0], .92, "short-name-correction", true, "unique short Chinese OCR correction");
        if (shortCorrection.Length > 1)
            return Ambiguous(rawText, camp, .92, "ambiguous", shortCorrection.Select(item => item.Name));

        var scored = candidates
            .Select(candidate => new ScoredCandidate(
                candidate,
                Math.Max(_characterSimilarity.Similarity(candidate.Normalized, normalizedText),
                    normalizedText.Length >= 4 ? CandidateAliases(candidate.Character).Where(alias=>alias.Length>=4).Select(alias=>_characterSimilarity.Similarity(alias,normalizedText)).DefaultIfEmpty(0).Max() : 0)))
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Candidate.Name, StringComparer.Ordinal)
            .ToArray();

        var best = scored.FirstOrDefault();
        if (best != null)
        {
            var second = scored.Length > 1 ? scored[1].Score : 0;
            var gap = best.Score - second;
            if (best.Score >= CharacterMatchThreshold && gap >= ClearFuzzyGap)
            {
                var safe = best.Score >= SafeFuzzyThreshold;
                return Resolved(
                    rawText,
                    camp,
                    best.Candidate,
                    best.Score,
                    "jaro-winkler",
                    safe,
                    $"best score {best.Score:0.00}; second {second:0.00}; gap {gap:0.00}");
            }

            if (best.Score >= CharacterMatchThreshold)
                return Ambiguous(rawText, camp, best.Score, "ambiguous", scored.Take(3).Select(item => item.Candidate.Name));
        }

        return Unresolved(rawText, camp, best?.Score ?? 0, "unresolved", "no unique candidate above threshold");
    }

    /// <inheritdoc/>
    public string? ResolveCharacterName(string text, Camp camp) =>
        ResolveCharacterDetailed(text, camp).CanonicalName;

    /// <inheritdoc/>
    public Character? ResolveCharacter(string text, Camp camp) =>
        ResolveCharacterDetailed(text, camp).Character;

    /// <inheritdoc/>
    public async Task<CharacterResolveApplyResult> SelectSurvivorFromTextAsync(
        int playerIndex,
        string text,
        bool playAnimation = true,
        bool isRecordGlobalBan = true)
    {
        var result = ResolveCharacterDetailed(text, Camp.Sur);
        if (result.Character == null || !result.IsAutoApplySafe)
            return new(result, false, $"Not applied: {result.Reason}");

        await SelectSurvivorAsync(playerIndex, result.Character, playAnimation, isRecordGlobalBan);
        return new(result, true, $"Applied survivor[{playerIndex}] = {result.CanonicalName}.");
    }

    /// <inheritdoc/>
    public async Task<CharacterResolveApplyResult> SelectHunterFromTextAsync(
        string text,
        bool playAnimation = true,
        bool isRecordGlobalBan = true)
    {
        var result = ResolveCharacterDetailed(text, Camp.Hun);
        if (result.Character == null || !result.IsAutoApplySafe)
            return new(result, false, $"Not applied: {result.Reason}");

        await SelectHunterAsync(result.Character, playAnimation, isRecordGlobalBan);
        return new(result, true, $"Applied hunter = {result.CanonicalName}.");
    }

    /// <inheritdoc/>
    public async Task<CharacterResolveApplyResult> BanCharacterFromTextAsync(
        Camp camp,
        int index,
        string text,
        bool playAnimation = true)
    {
        var result = ResolveCharacterDetailed(text, camp);
        if (result.Character == null || !result.IsAutoApplySafe)
            return new(result, false, $"Not applied: {result.Reason}");

        await BanCharacterAsync(camp, index, result.Character, playAnimation);
        return new(result, true, $"Applied {camp} ban[{index}] = {result.CanonicalName}.");
    }

    /// <inheritdoc/>
    public async Task SelectSurvivorAsync(int playerIndex, Character? character, bool playAnimation = true, bool isRecordGlobalBan = true)
    {
        await InvokeOnUiAsync(() => SelectSurvivorOnUiAsync(playerIndex, character, playAnimation, isRecordGlobalBan));
    }

    private Task SelectSurvivorOnUiAsync(int playerIndex, Character? character, bool playAnimation, bool isRecordGlobalBan)
    {
        if (!playAnimation)
        {
            CommitSurvivorPick(playerIndex, character, isRecordGlobalBan);
            characterTransitionQueue?.SynchronizeImmediately();
            return Task.CompletedTask;
        }

        characterTransitionQueue?.EnsureCurrentGame();
        var oldCharacter = sharedDataService.CurrentGame.SurPlayerList[playerIndex].Character;
        CommitSurvivorPick(playerIndex, character, isRecordGlobalBan);
        characterTransitionQueue?.EnqueuePick(Camp.Sur, playerIndex, oldCharacter, character);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task SelectHunterAsync(Character? character, bool playAnimation = true, bool isRecordGlobalBan = true)
    {
        await InvokeOnUiAsync(() => SelectHunterOnUiAsync(character, playAnimation, isRecordGlobalBan));
    }

    private Task SelectHunterOnUiAsync(Character? character, bool playAnimation, bool isRecordGlobalBan)
    {
        if (!playAnimation)
        {
            CommitHunterPick(character, isRecordGlobalBan);
            characterTransitionQueue?.SynchronizeImmediately();
            return Task.CompletedTask;
        }

        characterTransitionQueue?.EnsureCurrentGame();
        var oldCharacter = sharedDataService.CurrentGame.HunPlayer.Character;
        CommitHunterPick(character, isRecordGlobalBan);
        characterTransitionQueue?.EnqueuePick(Camp.Hun, -1, oldCharacter, character);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task BanCharacterAsync(Camp camp, int index, Character? character, bool playAnimation = true)
    {
        return InvokeOnUiAsync(() => BanCharacterOnUi(camp, index, character));
    }

    private void BanCharacterOnUi(Camp camp, int index, Character? character)
    {
        // 更新数据
        if (camp == Camp.Sur)
        {
            sharedDataService.CurrentGame.CurrentSurBannedList[index] = character;
            sharedDataService.CurrentGame.BpSlotCommitState.SurvivorBans[index] = character is null
                ? BpSlotCommitState.Pending
                : BpSlotCommitState.CommittedCharacter;
        }
        else
        {
            sharedDataService.CurrentGame.CurrentHunBannedList[index] = character;
            sharedDataService.CurrentGame.BpSlotCommitState.HunterBans[index] = character is null
                ? BpSlotCommitState.Pending
                : BpSlotCommitState.CommittedCharacter;
        }
        
        CharacterBanned?.Invoke(this, new CharacterBannedEventArgs(camp, index));
    }

    /// <inheritdoc/>
    public Task CommitEmptyBanAsync(Camp camp, int index, bool playAnimation = true) =>
        InvokeOnUiAsync(() => CommitEmptyBanOnUi(camp, index));

    private void CommitEmptyBanOnUi(Camp camp, int index)
    {
        if (camp == Camp.Sur)
        {
            sharedDataService.CurrentGame.CurrentSurBannedList[index] = null;
            sharedDataService.CurrentGame.BpSlotCommitState.SurvivorBans[index] = BpSlotCommitState.CommittedEmpty;
        }
        else
        {
            sharedDataService.CurrentGame.CurrentHunBannedList[index] = null;
            sharedDataService.CurrentGame.BpSlotCommitState.HunterBans[index] = BpSlotCommitState.CommittedEmpty;
        }

        CharacterBanned?.Invoke(this, new CharacterBannedEventArgs(camp, index));
    }

    /// <inheritdoc/>
    public Task CommitEmptySurvivorPickAsync(int playerIndex, bool playAnimation = true) =>
        InvokeOnUiAsync(() =>
        {
            CommitSurvivorPick(playerIndex, null, isRecordGlobalBan: true, BpSlotCommitState.CommittedEmpty);
            characterTransitionQueue?.SynchronizeImmediately();
        });

    /// <inheritdoc/>
    public Task CommitEmptyHunterPickAsync(bool playAnimation = true) =>
        InvokeOnUiAsync(() =>
        {
            CommitHunterPick(null, isRecordGlobalBan: true, BpSlotCommitState.CommittedEmpty);
            characterTransitionQueue?.SynchronizeImmediately();
        });

    /// <inheritdoc/>
    public async Task SwapSurvivorsAsync(int sourceIndex, int targetIndex, bool playAnimation = true)
    {
        await InvokeOnUiAsync(() => SwapSurvivorsOnUiAsync(sourceIndex, targetIndex, playAnimation));
    }

    private Task SwapSurvivorsOnUiAsync(int sourceIndex, int targetIndex, bool playAnimation)
    {
        if (!playAnimation)
        {
            CommitSurvivorSwap(sourceIndex, targetIndex);
            characterTransitionQueue?.SynchronizeImmediately();
            return Task.CompletedTask;
        }

        characterTransitionQueue?.EnsureCurrentGame();
        var sourceCharacter = sharedDataService.CurrentGame.SurPlayerList[sourceIndex].Character;
        var targetCharacter = sharedDataService.CurrentGame.SurPlayerList[targetIndex].Character;
        CommitSurvivorSwap(sourceIndex, targetIndex);
        characterTransitionQueue?.EnqueueSwap(sourceIndex, targetIndex, sourceCharacter, targetCharacter);
        return Task.CompletedTask;
    }

    private void CommitSurvivorPick(
        int playerIndex,
        Character? character,
        bool isRecordGlobalBan,
        BpSlotCommitState? explicitCommitState = null)
    {
        sharedDataService.CurrentGame.SurPlayerList[playerIndex].Character = character;
        sharedDataService.CurrentGame.BpSlotCommitState.SurvivorPicks[playerIndex] = explicitCommitState ??
            (character is null ? BpSlotCommitState.Pending : BpSlotCommitState.CommittedCharacter);
        if (isRecordGlobalBan && sharedDataService.CurrentGame.GameProgress is > GameProgress.Free and < GameProgress.Game4FirstHalf)
        {
            var targetIndex = (int)sharedDataService.CurrentGame.GameProgress / 2 * 4 + playerIndex;
            sharedDataService.CurrentGame.SurTeam.GlobalBannedSurRecordList[targetIndex] = character;
        }

        CharacterSelected?.Invoke(this, new CharacterSelectedEventArgs(Camp.Sur, playerIndex));
    }

    private void CommitHunterPick(
        Character? character,
        bool isRecordGlobalBan,
        BpSlotCommitState? explicitCommitState = null)
    {
        sharedDataService.CurrentGame.HunPlayer.Character = character;
        sharedDataService.CurrentGame.BpSlotCommitState.HunterPick = explicitCommitState ??
            (character is null ? BpSlotCommitState.Pending : BpSlotCommitState.CommittedCharacter);
        if (isRecordGlobalBan && sharedDataService.CurrentGame.GameProgress is > GameProgress.Free and < GameProgress.Game4FirstHalf)
        {
            var targetIndex = (int)sharedDataService.CurrentGame.GameProgress / 2;
            sharedDataService.CurrentGame.HunTeam.GlobalBannedHunRecordList[targetIndex] = character;
        }

        CharacterSelected?.Invoke(this, new CharacterSelectedEventArgs(Camp.Hun, -1));
    }

    private void CommitSurvivorSwap(int sourceIndex, int targetIndex)
    {
                if (sourceIndex == targetIndex) return;
        sharedDataService.CurrentGame.SwapCharactersInPlayers(sourceIndex, targetIndex);
        // Keep pending global record in sync with reordered authoritative pick slots.
        if (sharedDataService.CurrentGame.GameProgress is > GameProgress.Free and < GameProgress.Game4FirstHalf)
        {
            var offset = (int)sharedDataService.CurrentGame.GameProgress / 2 * 4;
            var record = sharedDataService.CurrentGame.SurTeam.GlobalBannedSurRecordList;
            (record[offset + sourceIndex], record[offset + targetIndex]) = (record[offset + targetIndex], record[offset + sourceIndex]);
        }
        (sharedDataService.CurrentGame.BpSlotCommitState.SurvivorPicks[sourceIndex],
            sharedDataService.CurrentGame.BpSlotCommitState.SurvivorPicks[targetIndex]) =
            (sharedDataService.CurrentGame.BpSlotCommitState.SurvivorPicks[targetIndex],
                sharedDataService.CurrentGame.BpSlotCommitState.SurvivorPicks[sourceIndex]);
        CharacterSelected?.Invoke(this, new CharacterSelectedEventArgs(Camp.Sur, sourceIndex));
        CharacterSelected?.Invoke(this, new CharacterSelectedEventArgs(Camp.Sur, targetIndex));
    }

    private Task InvokeOnUiAsync(Action action) => InvokeOnUiAsync(() => { action(); return Task.CompletedTask; });
    private Task InvokeOnUiAsync(Func<Task> action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatch(async () => { try { await action(); done.SetResult(); } catch(Exception ex) { done.TrySetException(ex); } });
        return done.Task;
    }

    private static string? GetCharacterName(Character? character) =>
        HasCharacter(character) ? character!.Name : null;

    private static bool HasCharacter(Character? character) =>
        character is not null && !string.IsNullOrWhiteSpace(character.Name);

    private IEnumerable<CharacterCandidate> GetCandidates(Camp camp)
    {
        var values = camp == Camp.Sur
            ? sharedDataService.SurCharaDict.Values
            : sharedDataService.HunCharaDict.Values;
        return values
            .Where(HasCharacter)
            .Select(character => new CharacterCandidate(
                character,
                character.Name,
                NormalizeCharacterName(character.Name)))
            .Where(candidate => candidate.Normalized.Length > 0)
            .DistinctBy(candidate => (candidate.Name, candidate.Character.ImageFileName));
    }

    // Original localized catalogs share stable image file names; convert aliases to active locale's actual model.
    private readonly Dictionary<(Camp,string),HashSet<string>> _localizedAliases = LoadAliases(sharedDataService.ResourceRoot);
    private static Dictionary<(Camp,string),HashSet<string>> LoadAliases(string root)
    {
        var result = new Dictionary<(Camp,string),HashSet<string>>();
        foreach(var file in new[]{"CharacterList.json","CharacterList-en-US.json","CharacterList-ja-JP.json"})
        {
            var path=Path.Combine(root,"data",file);
            if (!File.Exists(path)) continue;
            foreach(var (name,value) in neo_bpsys_wpf.Core.GameJson.ReadCharacters(File.ReadAllText(path)))
            {
                var key=(value.Camp,value.ImageFileName);
                if (!result.TryGetValue(key,out var set)) result[key]=set=new(StringComparer.Ordinal);
                var character=new Character(name,value.Camp,value.ImageFileName,value.Abbrev,value.FullSpell);
                foreach(var alias in new[]{name,character.FullSpell,character.Abbrev}.Concat(EnumeratePinyinAlternatives(name)))
                {
                    var normalized=NormalizeCharacterName(alias);
                    if(normalized.Length>0) set.Add(normalized);
                }
            }
        }
        return result;
    }
    // Polyphonic characters (e.g. Chinese diao/tiao) can have several valid full spellings.
    // Keep combinations bounded and never auto-apply ambiguity across canonical characters.
    private static IEnumerable<string> EnumeratePinyinAlternatives(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !name.All(IsCjk)) yield break;
        const PinyinFormat format=PinyinFormat.WITHOUT_TONE|PinyinFormat.LOWERCASE|PinyinFormat.WITH_U_AND_COLON|PinyinFormat.WITH_V;
        List<string> combinations=[""];
        foreach(var symbol in name)
        {
            var variants=Pinyin4Net.GetPinyin(symbol,format);
            if(variants is null || variants.Length==0) yield break;
            combinations=combinations.SelectMany(prefix=>variants.Select(v=>prefix+v)).Distinct(StringComparer.Ordinal).Take(64).ToList();
        }
        foreach(var variant in combinations) yield return variant;
    }

    private HashSet<string> CandidateAliases(Character character)
    {
        var set = _localizedAliases.TryGetValue((character.Camp,character.ImageFileName),out var values)
            ? new HashSet<string>(values,StringComparer.Ordinal) : new(StringComparer.Ordinal);
        foreach(var alias in new[]{character.Name,character.FullSpell,character.Abbrev})
        {
            var normalized=NormalizeCharacterName(alias);
            if(normalized.Length>0) set.Add(normalized);
        }
        return set;
    }

    private static CharacterResolveResult Resolved(
        string rawText,
        Camp camp,
        CharacterCandidate candidate,
        double score,
        string matchMode,
        bool isAutoApplySafe,
        string reason) =>
        new(
            rawText,
            camp,
            candidate.Character,
            candidate.Name,
            score,
            matchMode,
            isAutoApplySafe,
            reason);

    private static CharacterResolveResult Unresolved(
        string rawText,
        Camp camp,
        double score,
        string matchMode,
        string reason) =>
        new(rawText, camp, null, null, score, matchMode, false, reason);

    private static CharacterResolveResult Ambiguous(
        string rawText,
        Camp camp,
        double score,
        string matchMode,
        IEnumerable<string> candidates) =>
        new(rawText, camp, null, null, Math.Min(score, .89), matchMode, false, $"ambiguous candidates: {string.Join(", ", candidates)}");

    private static CharacterCandidate[] FindShortNameCorrection(
        IReadOnlyList<CharacterCandidate> candidates,
        string normalizedText)
    {
        if (normalizedText.Length is < 2 or > 3 || !normalizedText.All(IsCjk))
            return [];

        return candidates
            .Where(candidate => candidate.Normalized.Length == normalizedText.Length)
            .Where(candidate => candidate.Normalized.All(IsCjk))
            .Where(candidate => CharacterDistance(candidate.Normalized, normalizedText) == 1)
            .ToArray();
    }

    private static int CharacterDistance(string left, string right)
    {
        if (left.Length != right.Length)
            return int.MaxValue;
        var distance = 0;
        for (var i = 0; i < left.Length; i++)
            if (left[i] != right[i])
                distance++;
        return distance;
    }

    private static bool IsCjk(char value) =>
        value is >= '\u3400' and <= '\u9fff';

    private static string NormalizeCharacterName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var normalized = StripDecorativeQuotes(name.Normalize(NormalizationForm.FormKC).Trim()).ToLowerInvariant();
        return CharacterNameNoiseRegex().Replace(normalized, string.Empty);
    }

    private static string StripDecorativeQuotes(string value)
    {
        var trimmed = value.Trim();
        var changed = true;
        while (changed && trimmed.Length >= 2)
        {
            changed = false;
            foreach (var (left, right) in QuotePairs)
            {
                if (trimmed[0] != left || trimmed[^1] != right) continue;
                trimmed = trimmed[1..^1].Trim();
                changed = true;
                break;
            }
        }

        return trimmed;
    }

    private sealed record CharacterCandidate(Character Character, string Name, string Normalized);
    private sealed record ScoredCandidate(CharacterCandidate Candidate, double Score);

    private static readonly (char Left, char Right)[] QuotePairs =
    [
        ('"', '"'), ('“', '”'), ('”', '“'), ('『', '』'), ('「', '」'), ('《', '》'), ('〈', '〉'), ('‘', '’'), ('\'', '\'')
    ];

    [GeneratedRegex(@"[\s\p{P}\p{S}]+", RegexOptions.CultureInvariant)]
    private static partial Regex CharacterNameNoiseRegex();

    /// <inheritdoc/>
    public event EventHandler<CharacterBannedEventArgs>? CharacterBanned;
    
    /// <inheritdoc/>
    public event EventHandler<CharacterSelectedEventArgs>? CharacterSelected;
}
