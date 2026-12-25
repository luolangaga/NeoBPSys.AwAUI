using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Events;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Messages;
using neo_bpsys_wpf.Core.Models;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace neo_bpsys_wpf.Core.Services;

/// <summary>
/// 对局引导服务, 实现了 <see cref="IGameGuidanceService"/> 接口，负责对局引导功能
/// </summary>
/// <param name="sharedDataService"></param>
/// <param name="navigationService"></param>
/// <param name="infoBarService"></param>
public sealed class PortableGameGuidanceService(
    PortableSharedDataService sharedDataService,
    string rulePath,
    Action<GameAction>? navigate = null,
    Action<string>? notice = null,
    Func<string,string>? localize = null)
{
    private readonly PortableSharedDataService _sharedDataService = sharedDataService;
    private readonly string _guidanceFilePath = rulePath;
    private GameProperty? _currentGameProperty = new();
    private string L(string key) => localize?.Invoke(key) ?? key;

    private int _currentStep = -1;

    private bool _isGuidanceStarted;
    private string? _pendingGuidanceStopReason;

    /// <inheritdoc/>
    public event EventHandler<GameGuidanceStateChangedEventArgs>? GuidanceStateChanged;

    /// <inheritdoc/>
    public event EventHandler<GameGuidanceStateChangedEventArgs>? GuidanceStarted;

    /// <inheritdoc/>
    public event EventHandler<GameGuidanceStateChangedEventArgs>? GuidanceStopped;

    /// <inheritdoc/>
    public event EventHandler<GameGuidanceStateChangedEventArgs>? GuidanceCancelled;

    /// <inheritdoc/>
    public event EventHandler<GameGuidanceStepChangedEventArgs>? GuidanceStepChanged;

    /// <inheritdoc/>
    public event EventHandler<GameGuidanceHighlightChangedEventArgs>? GuidanceHighlightChanged;

    /// <inheritdoc/>
    public event EventHandler<GameGuidanceHighlightChangedEventArgs>? GuidanceHighlightCleared;

    /// <inheritdoc/>
    public bool IsGuidanceStarted
    {
        get => _isGuidanceStarted;
        set
        {
            if (_isGuidanceStarted == value) return;
            var oldValue = _isGuidanceStarted;
            _isGuidanceStarted = value;
            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<bool>(this, nameof(IsGuidanceStarted),
                oldValue, value));
            var args = CreateStateChangedArgs(value, _pendingGuidanceStopReason);
            _pendingGuidanceStopReason = null;
            GuidanceStateChanged?.Invoke(this, args);
            if (value)
            {
                GuidanceStarted?.Invoke(this, args);
            }
            else if (string.Equals(args.Reason, "Cancelled", StringComparison.Ordinal))
            {
                GuidanceCancelled?.Invoke(this, args);
            }
            else
            {
                GuidanceStopped?.Invoke(this, args);
            }
        }
    }

    /// <summary>
    /// 读取对局规则文件
    /// </summary>
    /// <param name="gameProgress"></param>
    /// <returns></returns>
    /// <exception cref="FileNotFoundException"></exception>
    /// <exception cref="GuidanceNotSupportedException"></exception>
    private GameProperty? ReadGamePropertyFromFile(GameProgress gameProgress)
    {
        if (!File.Exists(_guidanceFilePath))
        {
            notice?.Invoke(L("GameRuleFileNotFound"));
            throw new FileNotFoundException();
        }

        var gameRuleFileContent = File.ReadAllText(_guidanceFilePath);
        var content =
            JsonSerializer.Deserialize(gameRuleFileContent, GuidanceJsonContext.Default.DictionaryGameProgressGameProperty);
        if (content == null || gameProgress == GameProgress.Free)
        {
            throw new NotSupportedException();
        }

        return content.TryGetValue(gameProgress, out var property) ? property : throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public async Task<string?> StartGuidance(bool isNavigatePageEnable = true)
    {

        if (IsGuidanceStarted)
        {
            notice?.Invoke(L("GameAlreadyStarted"));
            return null;
        }

        try
        {
            _currentGameProperty = ReadGamePropertyFromFile(_sharedDataService.CurrentGame.GameProgress);
        }
        catch (NotSupportedException)
        {
            notice?.Invoke(L("GuidanceNotAvailableInFree"));
            return null;
        }
        catch (Exception ex)
        {
            notice?.Invoke($"{L("GameRuleFileError")}\n{ex}");
            return null;
        }

        if (_currentGameProperty != null)
        {
            _currentStep = -1;
            _sharedDataService.SetBanCount(BanListName.CanCurrentSurBanned, _currentGameProperty.SurCurrentBan);
            _sharedDataService.SetBanCount(BanListName.CanCurrentHunBanned, _currentGameProperty.HunCurrentBan);
            _sharedDataService.SetBanCount(BanListName.CanGlobalSurBanned, _currentGameProperty.SurGlobalBan);
            _sharedDataService.SetBanCount(BanListName.CanGlobalHunBanned, _currentGameProperty.HunGlobalBan);
            _sharedDataService.CurrentGame.SurTeam.UpdateGlobalBanFromRecord();
            _sharedDataService.CurrentGame.HunTeam.UpdateGlobalBanFromRecord();
            IsGuidanceStarted = true;
            var nextStepResult = await NextStepAsync(isNavigatePageEnable);
            return nextStepResult;
        }

        notice?.Invoke(L("GameRuleFileError"));

        return null;
    }

    /// <inheritdoc/>
    public void StopGuidance()
    {

        if (!IsGuidanceStarted)
        {
            notice?.Invoke(L("PleaseStartGameFirst"));
            return;
        }

        _pendingGuidanceStopReason = "Cancelled";
        
        WeakReferenceMessenger.Default.Send(new HighlightMessage(null, null));
        PublishHighlight(null, null);
        IsGuidanceStarted = false;
    }

    /// <inheritdoc/>
    public void CompleteGuidance(string reason = "SmartBpCharacterBpEnded")
    {

        if (!IsGuidanceStarted)
            return;

        _pendingGuidanceStopReason = string.IsNullOrWhiteSpace(reason)
            ? "SmartBpCharacterBpEnded"
            : reason;
        
        WeakReferenceMessenger.Default.Send(new HighlightMessage(null, null));
        PublishHighlight(null, null);
        IsGuidanceStarted = false;
    }

    private GameGuidanceStateChangedEventArgs CreateStateChangedArgs(bool isStarted, string? reason)
    {
        var currentStepIndex = _currentStep;
        var currentStep = _currentGameProperty is not null
                          && currentStepIndex >= 0
                          && currentStepIndex < _currentGameProperty.WorkFlow.Count
            ? _currentGameProperty.WorkFlow[currentStepIndex]
            : null;

        return new GameGuidanceStateChangedEventArgs(
            isStarted,
            reason ?? (isStarted ? "Started" : "Stopped"),
            currentStep?.Time,
            currentStep is null ? null : currentStepIndex,
            currentStep?.Action,
            currentStep?.Index);
    }

    /// <inheritdoc/>
    public async Task<string?> NextStepAsync(bool isNavigatePageEnable = true)
    {

        if (!IsGuidanceStarted)
        {
            notice?.Invoke(L("PleaseStartGameFirst"));
            return null;
        }

        if (_currentGameProperty != null)
        {
            if (_currentStep + 1 < _currentGameProperty.WorkFlow.Count)
            {
                var result = await HandleStepChange(_currentStep + 1, isNavigatePageEnable);
                return result.Error ?? result.ActionName;
            }

            notice?.Invoke(L("AlreadyLastStep"));
            WeakReferenceMessenger.Default.Send(new HighlightMessage(GameAction.EndGuidance, null));
            PublishHighlight(GameAction.EndGuidance, null);
        }
        else
        {
            notice?.Invoke(L("GameInfoError"));
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<string?> PrevStepAsync(bool isNavigatePageEnable = true)
    {

        if (!IsGuidanceStarted)
        {
            notice?.Invoke(L("PleaseStartGameFirst"));
            return null;
        }

        if (_currentGameProperty != null)
        {
            if (_currentStep > 0)
            {
                var result = await HandleStepChange(_currentStep - 1, isNavigatePageEnable);
                return result.Error ?? result.ActionName;
            }

            notice?.Invoke(L("AlreadyFirstStep"));
        }
        else
        {
            notice?.Invoke(L("GameInfoError"));
        }

        return null;
    }

    /// <inheritdoc />
    public GameGuidanceRuntimeSnapshot GetRuntimeSnapshot()
    {
        IReadOnlyList<GameGuidanceStepSnapshot> workflow = _currentGameProperty?.WorkFlow.Select((step, index) =>
            new GameGuidanceStepSnapshot(index, step.Action,
                Array.AsReadOnly(step.Index?.ToArray() ?? []), step.Time)).ToList().AsReadOnly() ?? [];
        var current = _currentStep >= 0 && _currentStep < workflow.Count ? workflow[_currentStep] : null;
        return new(IsGuidanceStarted, _currentStep, current?.Action,
            current?.Indexes ?? Array.AsReadOnly<int>([]), current?.Time, workflow);
    }

    /// <inheritdoc />
    public async Task<string?> MoveToStepAsync(int stepIndex, bool isNavigatePageEnable = true)
    {

        if (!IsGuidanceStarted)
        {
            notice?.Invoke(L("PleaseStartGameFirst"));
            return null;
        }
        if (_currentGameProperty == null || stepIndex < 0 || stepIndex >= _currentGameProperty.WorkFlow.Count)
            return L("GameInfoError");
        var result = await HandleStepChange(stepIndex, isNavigatePageEnable);
        return result.Error;
    }

    private async Task<StepChangeResult> HandleStepChange(int newStepIndex, bool isNavigatePageEnable = true)
    {

        if (_currentGameProperty == null) return new(null, "N/A");
        var previousStepIndex = _currentStep;
        var previousStep = previousStepIndex >= 0 && previousStepIndex < _currentGameProperty.WorkFlow.Count
            ? _currentGameProperty.WorkFlow[previousStepIndex]
            : null;
        var thisStep = _currentGameProperty.WorkFlow[newStepIndex];

        var stepChangedPublished = false;
        try
        {
            _currentStep = newStepIndex;

            //切换页面
            if (thisStep.Action != GameAction.PickCamp && isNavigatePageEnable)
                navigate?.Invoke(thisStep.Action);
            //设置计时器
            _sharedDataService.TimerStart(thisStep.Time);
            //等待待选框动画就位
            // The shell supplies its own visual transition; update guidance atomically.
            await Task.CompletedTask;

            var actionName = L(thisStep.Action.ToString());
            var args = new GameGuidanceStepChangedEventArgs(
                stepIndex: _currentStep,
                action: thisStep.Action,
                index: thisStep.Index,
                time: thisStep.Time,
                previousStepIndex: previousStep is null ? null : previousStepIndex,
                previousAction: previousStep?.Action,
                previousIndex: previousStep?.Index,
                previousTime: previousStep?.Time);

            //触发步骤变化事件
            GuidanceStepChanged?.Invoke(this, args);
            stepChangedPublished = true;

            //触发高亮变化事件
            PublishHighlight(thisStep.Action, thisStep.Index);

            //广播高亮消息
            WeakReferenceMessenger.Default.Send(new HighlightMessage(thisStep.Action, thisStep.Index));

            return new(actionName, null);
        }
        catch (Exception ex)
        {
            if (!stepChangedPublished)
            {
                _currentStep = previousStepIndex;
            }
            return new(null, ex.Message);
        }
    }

    private void PublishHighlight(GameAction? action, List<int>? indexes)
    {
        var args = new GameGuidanceHighlightChangedEventArgs(action, indexes);
        GuidanceHighlightChanged?.Invoke(this, args);
        if (action is null)
        {
            GuidanceHighlightCleared?.Invoke(this, args);
        }
    }

    private GameAction? GetActionForStep(int stepIndex)
    {
        if (_currentGameProperty is null || stepIndex < 0 || stepIndex >= _currentGameProperty.WorkFlow.Count)
        {
            return null;
        }

        return _currentGameProperty.WorkFlow[stepIndex].Action;
    }

    private static string FormatIndexes(IEnumerable<int>? indexes)
        => indexes is null ? "[]" : $"[{string.Join(", ", indexes)}]";

    private readonly record struct StepChangeResult(string? ActionName, string? Error);

    /// <summary>
    /// 对局属性（包含各阶段禁选数量与工作流）。
    /// </summary>
    public class GameProperty
    {
        /// <summary>
        /// 求生者当局禁用数量。
        /// </summary>
        public int SurCurrentBan { get; set; } = 4;
        /// <summary>
        /// 监管者当局禁用数量。
        /// </summary>
        public int HunCurrentBan { get; set; } = 2;
        /// <summary>
        /// 求生者全局禁用数量。
        /// </summary>
        public int SurGlobalBan { get; set; } = 9;
        /// <summary>
        /// 监管者全局禁用数量。
        /// </summary>
        public int HunGlobalBan { get; set; } = 3;
        /// <summary>
        /// 对局工作流步骤列表。
        /// </summary>
        public List<Step> WorkFlow { get; set; } = [];
    }

    /// <summary>
    /// 对局引导工作流步骤。
    /// </summary>
    public class Step
    {
        /// <summary>
        /// 步骤对应的游戏动作。
        /// </summary>
        public GameAction Action { get; set; }
        /// <summary>
        /// 步骤关联的索引列表。
        /// </summary>
        public List<int> Index { get; set; } = [];
        /// <summary>
        /// 步骤时限（秒），可为 <see langword="null"/>。
        /// </summary>
        public int? Time { get; set; }
    }
}


[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(Dictionary<GameProgress, PortableGameGuidanceService.GameProperty>))]
internal partial class GuidanceJsonContext : JsonSerializerContext { }
