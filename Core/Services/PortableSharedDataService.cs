using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Events;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Messages;
using neo_bpsys_wpf.Core.Models;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Game = neo_bpsys_wpf.Core.Models.Game;
using Team = neo_bpsys_wpf.Core.Models.Team;

namespace neo_bpsys_wpf.Core.Services;

/// <summary>
/// 共享数据服务, 实现了 <see cref="ISharedDataService"/> 接口，负责全局的共享数据
/// </summary>
public sealed class PortableSharedDataService : INotifyPropertyChanged, IDisposable
{
    public Settings Settings { get; private set; }
    public string ResourceRoot => _resourceRoot;
    private readonly Action<string>? _notice;
    private readonly string _resourceRoot;
    private readonly Action<Action> _dispatch;
    private readonly Timer _timer;
    private int _timerGeneration;

    #region 初始化

    public PortableSharedDataService(Settings settings, string resourceRoot, Action<Action>? dispatch = null,
        Action<string>? notice = null)
    {
        Settings = settings;
        _notice = notice;
        _resourceRoot = resourceRoot;
        _dispatch = dispatch ?? (action => action());
        _timer = new Timer(_ =>
        {
            var generation = Volatile.Read(ref _timerGeneration);
            _dispatch(() => { if (generation == _timerGeneration) Timer_Tick(null, EventArgs.Empty); });
        }, null, Timeout.Infinite, Timeout.Infinite);

        HomeTeam = new Team(Camp.Sur, TeamType.HomeTeam);
        AwayTeam = new Team(Camp.Hun, TeamType.AwayTeam);

        _currentGame = new Game(HomeTeam, AwayTeam, GameProgress.Free,archivedIsBo3Mode:false);

        var comparer = StringComparer.Create(Settings.CultureInfo, false);
        SurCharaDict = new SortedDictionary<string, Character>(comparer);
        HunCharaDict = new SortedDictionary<string, Character>(comparer);
        ReadCharaListFromFile(Settings.CultureInfo);

        CanCurrentSurBannedList = [.. Enumerable.Repeat(true, AppConstants.CurrentBanSurCount)];
        CanCurrentHunBannedList = [.. Enumerable.Repeat(true, AppConstants.CurrentBanHunCount)];
        CanGlobalSurBannedList = [.. Enumerable.Repeat(false, AppConstants.GlobalBanSurCount)];
        CanGlobalHunBannedList = [.. Enumerable.Repeat(false, AppConstants.GlobalBanHunCount)];

        CanCurrentSurBannedList.CollectionChanged += (_, e) =>
            HandleBanCollectionChanged(BanListName.CanCurrentSurBanned, e);
        CanCurrentHunBannedList.CollectionChanged += (_, e) =>
            HandleBanCollectionChanged(BanListName.CanCurrentHunBanned, e);
        CanGlobalSurBannedList.CollectionChanged += (_, e) =>
            HandleBanCollectionChanged(BanListName.CanGlobalSurBanned, e);
        CanGlobalHunBannedList.CollectionChanged += (_, e) =>
            HandleBanCollectionChanged(BanListName.CanGlobalHunBanned, e);


        SubscribeCurrentGameRelatedEvents(CurrentGame);
        Settings.PropertyChanged += OnSettingsPropertyChanged;

    }

    public void AttachSettings(Settings settings)
    {
        if (ReferenceEquals(Settings,settings)) return;
        Settings.PropertyChanged-=OnSettingsPropertyChanged;
        Settings=settings;
        Settings.PropertyChanged+=OnSettingsPropertyChanged;
        ReadCharaListFromFile(Settings.CultureInfo);
    }
    private void OnSettingsPropertyChanged(object? sender,PropertyChangedEventArgs args)
    {
        if(args.PropertyName==nameof(Settings.CultureInfo)) ReadCharaListFromFile(Settings.CultureInfo);
    }

    public string ActiveCharacterLanguage { get; private set; }="";
    public event EventHandler? CharacterCatalogChanged;

    public void ReadCharaListFromFile(CultureInfo cultureInfo)
    {
        var displayLanguage=PortableLanguagePolicy.DisplayLanguage(cultureInfo);
        var preferred=Path.Combine(_resourceRoot,"data",PortableLanguagePolicy.CharacterCatalogFile(cultureInfo));
        var fallback=Path.Combine(_resourceRoot,"data","CharacterList.json");
        var characterFile=File.Exists(preferred)?preferred:File.Exists(fallback)?fallback:null;
        if(characterFile is null)return;
        // Do not mutate or replace live catalogs until the complete replacement is validated.
        var characters=GameJson.ReadCharacters(File.ReadAllText(characterFile));
        var comparer=StringComparer.Create(PortableLanguagePolicy.EffectiveCulture(cultureInfo),false);
        var sur=new SortedDictionary<string,Character>(comparer);
        var hun=new SortedDictionary<string,Character>(comparer);
        foreach(var entry in characters)
        {
            var data=entry.Value;
            if(data is null||!Enum.IsDefined(data.Camp)||string.IsNullOrWhiteSpace(data.ImageFileName)||string.IsNullOrWhiteSpace(entry.Key))
                throw new InvalidDataException("Invalid localized character catalog entry.");
            var character=new Character(entry.Key,data.Camp,data.ImageFileName,data.Abbrev,data.FullSpell);
            (data.Camp==Camp.Sur?sur:hun).Add(entry.Key,character);
        }
        if(sur.Count==0||hun.Count==0)throw new InvalidDataException("Localized character catalog is incomplete.");
        var byId=sur.Values.Concat(hun.Values).GroupBy(c=>(c.Camp,c.ImageFileName)).ToDictionary(g=>g.Key,g=>g.ToArray());
        Character? Rebind(Character? old)
        {
            if(old is null||string.IsNullOrWhiteSpace(old.ImageFileName)||!byId.TryGetValue((old.Camp,old.ImageFileName),out var candidates))return old;
            return candidates.Length==1?candidates[0]:candidates.FirstOrDefault(c=>c.Name==old.Name)??old;
        }
        void RebindList(IList<Character?> list)
        {
            for(int i=0;i<list.Count;i++) {var next=Rebind(list[i]);if(!ReferenceEquals(next,list[i]))list[i]=next;}
        }
        // Publish canonical new dictionaries before changing slots in case an observer immediately resolves a character.
        SurCharaDict=sur;HunCharaDict=hun;
        ActiveCharacterLanguage=characterFile==fallback?"zh-CN":displayLanguage;
        foreach(var player in CurrentGame.SurPlayerList){var next=Rebind(player.Character);if(!ReferenceEquals(next,player.Character))player.Character=next;}
        var hunter=CurrentGame.HunPlayer;var hunterNext=Rebind(hunter.Character);if(!ReferenceEquals(hunterNext,hunter.Character))hunter.Character=hunterNext;
        RebindList(CurrentGame.CurrentSurBannedList);RebindList(CurrentGame.CurrentHunBannedList);
        foreach(var team in new[]{HomeTeam,AwayTeam})
        {
            RebindList(team.GlobalBannedSurList);RebindList(team.GlobalBannedHunList);
            RebindList(team.GlobalBannedSurRecordList);RebindList(team.GlobalBannedHunRecordList);
        }
        // This is a display-language change only: no commit-state resets, no BP transitions, no gameplay recording.
        WeakReferenceMessenger.Default.Send(new CharacterDictChangedMessage(this));
        CharacterCatalogChanged?.Invoke(this,EventArgs.Empty);
    }

    #endregion

    #region 队伍

    /// <summary>
    /// 主队
    /// </summary>
    public Team HomeTeam { get; set; }

    /// <summary>
    /// 客队
    /// </summary>
    public Team AwayTeam { get; set; }

    #endregion

    #region 对局

    private Game _currentGame;

    /// <summary>
    /// 当前对局
    /// </summary>
    public Game CurrentGame
    {
        get => _currentGame;
        private set
        {
            if (_currentGame == value) return;
            var oldPickedMap = _currentGame.PickedMap;
            var oldGameProgress = _currentGame.GameProgress;
            var isMapV2BannedChanged = IsMapV2BannedChanged(_currentGame, value);
            UnsubscribeCurrentGameRelatedEvents(_currentGame);
            _currentGame.DetachLiveSubscriptions();
            _currentGame = value;
            if(value.ArchivedIsBo3Mode is bool mode) IsBo3Mode=mode;
            else value.ArchivedIsBo3Mode=IsBo3Mode;
            SubscribeCurrentGameRelatedEvents(CurrentGame);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentGame)));
            CurrentGameChanged?.Invoke(this, EventArgs.Empty);
            if (oldPickedMap != CurrentGame.PickedMap)
            {
                PickedMapChanged?.Invoke(this, EventArgs.Empty);
            }

            if (oldGameProgress != CurrentGame.GameProgress)
            {
                GameProgressChanged?.Invoke(this, EventArgs.Empty);
            }

            if (isMapV2BannedChanged)
            {
                MapV2BannedChanged?.Invoke(this, EventArgs.Empty);
            }

            PublishMapV2PickingBorderStateForAllMaps();
        }
    }

    public void NewGame()
    {
        Team surTeam;
        Team hunTeam;
        if (HomeTeam.Camp == Camp.Sur)
        {
            surTeam = HomeTeam;
            hunTeam = AwayTeam;
        }
        else
        {
            surTeam = AwayTeam;
            hunTeam = HomeTeam;
        }

        var pickedMap = CurrentGame.PickedMap;
        var bannedMap = CurrentGame.BannedMap;
        var mapV2Dictionary = CurrentGame.MapV2Dictionary;
        var gameProgress = CurrentGame.GameProgress;
        var matchScore = CurrentGame.MatchScore.Clone();

        CurrentGame =
            new Game(surTeam, hunTeam, gameProgress, pickedMap, bannedMap, mapV2Dictionary, matchScore: matchScore,archivedIsBo3Mode:IsBo3Mode);

        _notice?.Invoke($"New game: {CurrentGame.Guid}");
    }

    public async Task ImportGameAsync(string filePath)
    {
        try
        {
            string json;
            await using(var input=new FileStream(Path.GetFullPath(filePath),FileMode.Open,FileAccess.Read,FileShare.Read,81920,true))
            {
                if(input.Length<=0||input.Length>16*1024*1024)throw new InvalidDataException("Game record is empty or too large.");
                using var reader=new StreamReader(input);json=await reader.ReadToEndAsync();
            }
            await RunOnOwnerAsync(() => {
            var hasSerializedMatchScore = HasSerializedMatchScore(json);
            var legacyScoreSnapshot = LegacyScoreSnapshot.FromJson(json);

            // Use a custom converter to resolve Character instances to the global shared instances
            var options = new JsonSerializerOptions(GameJsonContext.Default.Options);
            options.Converters.Add(new CharacterIdentityJsonConverter(SurCharaDict, HunCharaDict));

            var importedGame = JsonSerializer.Deserialize(json, new GameJsonContext(options).Game)
                               ?? throw new InvalidOperationException("Failed to deserialize game data.");

            try {
            if(importedGame.SurTeam.TeamType==importedGame.HunTeam.TeamType||
                !Enum.IsDefined(importedGame.SurTeam.TeamType)||!Enum.IsDefined(importedGame.HunTeam.TeamType)||
                !Enum.IsDefined(importedGame.GameProgress))throw new InvalidDataException("Invalid team identity or progress.");
            static void ValidateRoster(Team team)
            {
                if(team.SurMemberList.Count is <4 or >256||team.HunMemberList.Count is <1 or >256||
                   team.SurMemberList.Any(m=>m is null||m.Camp!=Camp.Sur)||team.HunMemberList.Any(m=>m is null||m.Camp!=Camp.Hun)||
                   team.SurMemberList.Count(m=>m.IsOnField)>4||team.HunMemberList.Count(m=>m.IsOnField)>1)
                    throw new InvalidDataException("Invalid game roster.");
            }
            ValidateRoster(importedGame.SurTeam);ValidateRoster(importedGame.HunTeam);
            // Validate and clone before modifying the permanent Home/Away team objects.
            var importedMatchScore = importedGame.MatchScore.Clone();

            // 更新队伍信息
            if (importedGame.SurTeam.TeamType == TeamType.HomeTeam)
            {
                HomeTeam.ImportTeamInfo(importedGame.SurTeam);
                AwayTeam.ImportTeamInfo(importedGame.HunTeam);
            }
            else
            {
                HomeTeam.ImportTeamInfo(importedGame.HunTeam);
                AwayTeam.ImportTeamInfo(importedGame.SurTeam);
            }

            // 导入的是当前生效状态；清除旧暂存记录，避免创建 Game 时覆盖导入的全局禁选。
            HomeTeam.ClearGlobalBanRecords();
            AwayTeam.ClearGlobalBanRecords();

            // The historical survivor/hunter assignment is authoritative, not whatever the operator currently has selected.
            Team surTeam=importedGame.SurTeam.TeamType==TeamType.HomeTeam?HomeTeam:AwayTeam;
            Team hunTeam=importedGame.HunTeam.TeamType==TeamType.HomeTeam?HomeTeam:AwayTeam;

            foreach (var pair in CurrentGame.MapV2Dictionary)
            {
                if (!importedGame.MapV2Dictionary.TryGetValue(pair.Key, out var importedMapV2))
                {
                    _notice?.Invoke($"Imported game missing map {pair.Key}; keeping existing state.");
                    continue;
                }

                pair.Value.IsPicked = importedMapV2.IsPicked;
                pair.Value.IsBanned = importedMapV2.IsBanned;
                pair.Value.IsGloballyDisabled = importedMapV2.IsGloballyDisabled;
                pair.Value.IsCampVisible = importedMapV2.IsCampVisible;
                pair.Value.IsBreathing = importedMapV2.IsBreathing;
                pair.Value.OperationTeam = importedMapV2.OperationTeam;
            }


            var shouldKeepLegacyScoreMirror = !hasSerializedMatchScore || !HasRecordedMatchScore(importedMatchScore);
            if (shouldKeepLegacyScoreMirror && legacyScoreSnapshot.HasScore)
            {
                _notice?.Invoke("Legacy score mirror retained; per-half history unavailable.");
            }

            CurrentGame = new Game(surTeam, hunTeam, importedGame.GameProgress, importedGame.PickedMap,
                importedGame.BannedMap,
                CurrentGame.MapV2Dictionary, importedGame.Guid, importedGame.StartTime,
                importedGame.SurPlayersData, importedGame.HunPlayerData,
                NormalizeBanList(importedGame.CurrentSurBannedList),
                NormalizeBanList(importedGame.CurrentHunBannedList),
                importedMatchScore, importedGame.BpSlotCommitState,importedGame.ArchivedIsBo3Mode);


            // Restore the deferred picks after constructing the historical game (effective bans remain historical).
            for(int n=0;n<surTeam.GlobalBannedSurRecordList.Count;n++)surTeam.GlobalBannedSurRecordList[n]=importedGame.SurTeam.GlobalBannedSurRecordList[n];
            for(int n=0;n<surTeam.GlobalBannedHunRecordList.Count;n++)surTeam.GlobalBannedHunRecordList[n]=importedGame.SurTeam.GlobalBannedHunRecordList[n];
            for(int n=0;n<hunTeam.GlobalBannedSurRecordList.Count;n++)hunTeam.GlobalBannedSurRecordList[n]=importedGame.HunTeam.GlobalBannedSurRecordList[n];
            for(int n=0;n<hunTeam.GlobalBannedHunRecordList.Count;n++)hunTeam.GlobalBannedHunRecordList[n]=importedGame.HunTeam.GlobalBannedHunRecordList[n];

            if (shouldKeepLegacyScoreMirror)
            {
                legacyScoreSnapshot.ApplyTo(CurrentGame);
            }

            _notice?.Invoke($"Game imported successfully: {filePath}");
            } finally { importedGame.DetachLiveSubscriptions(); }
            });
        }
        catch (Exception ex)
        {
            _notice?.Invoke($"Game import failed: {ex.Message}");
            throw;
        }
    }

    private void OnTeamSwapped(object? sender, EventArgs args) => TeamSwapped?.Invoke(this, EventArgs.Empty);

    private void SubscribeCurrentGameRelatedEvents(Game game)
    {
        game.TeamSwapped += OnTeamSwapped;
        game.PropertyChanged += OnCurrentGamePropertyChanged;
        foreach (var mapV2 in game.MapV2Dictionary.Values)
        {
            mapV2.PropertyChanged += OnMapV2PropertyChanged;
        }
    }

    private void UnsubscribeCurrentGameRelatedEvents(Game game)
    {
        game.TeamSwapped -= OnTeamSwapped;
        game.PropertyChanged -= OnCurrentGamePropertyChanged;
        foreach (var mapV2 in game.MapV2Dictionary.Values)
        {
            mapV2.PropertyChanged -= OnMapV2PropertyChanged;
        }
    }

    private void OnCurrentGamePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Game.PickedMap))
        {
            PickedMapChanged?.Invoke(this, EventArgs.Empty);
        }

        if (args.PropertyName == nameof(Game.GameProgress))
        {
            GameProgressChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnMapV2PropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MapV2.IsPicked) && sender is MapV2 { IsPicked: true })
        {
            IsMapV2Breathing = false;
        }

        if (args.PropertyName == nameof(MapV2.IsBanned) || args.PropertyName == nameof(MapV2.IsGloballyDisabled))
        {
            MapV2BannedChanged?.Invoke(this, EventArgs.Empty);
            if (sender is MapV2 mapV2)
            {
                PublishMapV2PickingBorderState(mapV2);
            }
        }
    }

    private void PublishMapV2PickingBorderStateForAllMaps()
    {
        foreach (var mapV2 in CurrentGame.MapV2Dictionary.Values)
        {
            PublishMapV2PickingBorderState(mapV2);
        }
    }

    private void PublishMapV2PickingBorderState(MapV2 mapV2)
    {
        var mapKey = CurrentGame.MapV2Dictionary
            .FirstOrDefault(pair => ReferenceEquals(pair.Value, mapV2))
            .Key;
        if (string.IsNullOrWhiteSpace(mapKey))
        {
            return;
        }

        MapV2PickingBorderStateChanged?.Invoke(
            this,
            new MapV2PickingBorderStateChangedEventArgs(
                mapKey,
                IsMapV2Breathing,
                mapV2.IsVisuallyBanned));
    }

    private static bool IsMapV2BannedChanged(Game oldGame, Game newGame)
    {
        if (ReferenceEquals(oldGame.MapV2Dictionary, newGame.MapV2Dictionary))
        {
            return false;
        }

        if (oldGame.MapV2Dictionary.Count != newGame.MapV2Dictionary.Count)
        {
            return true;
        }

        foreach (var (mapName, oldMapV2) in oldGame.MapV2Dictionary)
        {
            if (!newGame.MapV2Dictionary.TryGetValue(mapName, out var newMapV2))
            {
                return true;
            }

            if (oldMapV2.IsBanned != newMapV2.IsBanned)
            {
                return true;
            }

            if (oldMapV2.IsGloballyDisabled != newMapV2.IsGloballyDisabled)
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region 角色字典

    /// <summary>
    /// 求生者角色字典
    /// </summary>
    public SortedDictionary<string, Character> SurCharaDict { get; set; }

    /// <summary>
    /// 监管者角色字典
    /// </summary>
    public SortedDictionary<string, Character> HunCharaDict { get; set; }

    #endregion

    #region Ban 位相关

    /// <summary>
    /// 当局禁用(求生者)是否可禁用
    /// </summary>
    public ObservableCollection<bool> CanCurrentSurBannedList { get; set; }

    /// <summary>
    /// 当局禁用(监管者)是否可禁用
    /// </summary>
    public ObservableCollection<bool> CanCurrentHunBannedList { get; set; }

    /// <summary>
    /// 全局禁用(求生者)是否可禁用
    /// </summary>
    public ObservableCollection<bool> CanGlobalSurBannedList { get; set; }

    /// <summary>
    /// 全局禁用(监管者)是否可禁用
    /// </summary>
    public ObservableCollection<bool> CanGlobalHunBannedList { get; set; }

    /// <summary>
    /// 设置Ban位数量，第一个参数传入列表名称<br/>
    /// </summary>
    /// <param name="listName">传入的列表名称</param>
    /// <param name="count">Ban位数量</param>
    /// <exception cref="ArgumentException"></exception>
    public void SetBanCount(BanListName listName, int count)
    {
        switch (listName)
        {
            case BanListName.CanCurrentSurBanned:
                for (var i = 0; i < CanCurrentSurBannedList.Count; i++)
                    CanCurrentSurBannedList[i] = i < count;
                break;
            case BanListName.CanCurrentHunBanned:
                for (var i = 0; i < CanCurrentHunBannedList.Count; i++)
                    CanCurrentHunBannedList[i] = i < count;
                break;
            case BanListName.CanGlobalSurBanned:
                for (var i = 0; i < CanGlobalSurBannedList.Count; i++)
                    CanGlobalSurBannedList[i] = i < count;
                break;
            case BanListName.CanGlobalHunBanned:
                for (var i = 0; i < CanGlobalHunBannedList.Count; i++)
                    CanGlobalHunBannedList[i] = i < count;
                break;
            default:
                _notice?.Invoke($"Invalid ban list: {listName}");
                throw new ArgumentOutOfRangeException(nameof(listName), listName, null);
        }
    }

    /// <summary>
    /// 处理Ban位数量改变并触发事件通知
    /// </summary>
    /// <param name="banListName">ban 位列表名称</param>
    /// <param name="e">事件参数</param>
    private void HandleBanCollectionChanged(BanListName banListName, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Replace) return;
        var index = e.NewStartingIndex;
        BanCountChanged?.Invoke(this, new BanCountChangedEventArgs(banListName, index));
    }

    #endregion

    #region 倒计时



    private int _remainingSeconds = -1;
    private int _countDownTotalSeconds;

    /// <inheritdoc />
    public int CountDownTotalSeconds => _countDownTotalSeconds;

    /// <inheritdoc />
    public int CountDownRemainingSeconds => Math.Max(0, _remainingSeconds);

    /// <summary>
    /// 倒计时剩余时间
    /// </summary>
    public string RemainingSeconds
    {
        get => _remainingSeconds < 0 ? "VS" : _remainingSeconds.ToString();
        set
        {
            if (!int.TryParse(value, out _remainingSeconds))
                _remainingSeconds = 0;

            NotifyCountDownValueChanged();
        }
    }

    private static ObservableCollection<Character?>? NormalizeBanList(ObservableCollection<Character?>? banList) =>
        banList is { Count: > 0 } ? banList : null;

    private static bool HasSerializedMatchScore(string json)
    {
        var root = JsonNode.Parse(json)?.AsObject();
        return root?.ContainsKey(nameof(Game.MatchScore)) == true;
    }

    private static bool HasRecordedMatchScore(neo_bpsys_wpf.Core.Models.ScoreSystem.MatchScoreState matchScore) =>
        matchScore.Games
            .SelectMany(game => new[] { game.FirstHalf, game.SecondHalf })
            .Any(half => half.Result != null);

    private sealed record LegacyScoreSnapshot(ScoreSnapshot? SurScore, ScoreSnapshot? HunScore)
    {
        public bool HasScore => SurScore?.HasScore == true || HunScore?.HasScore == true;

        public static LegacyScoreSnapshot FromJson(string json)
        {
            try
            {
                var root = JsonNode.Parse(json)?.AsObject();
                return new LegacyScoreSnapshot(
                    ScoreSnapshot.FromTeamNode(root?[nameof(Game.SurTeam)]),
                    ScoreSnapshot.FromTeamNode(root?[nameof(Game.HunTeam)]));
            }
            catch (JsonException)
            {
                return new LegacyScoreSnapshot(null, null);
            }
        }

        public void ApplyTo(Game game)
        {
            SurScore?.ApplyTo(game.SurTeam.Score);
            HunScore?.ApplyTo(game.HunTeam.Score);
        }
    }

    private sealed record ScoreSnapshot(int Win, int Tie, int GameScores)
    {
        public bool HasScore => Win != 0 || Tie != 0 || GameScores != 0;

        public static ScoreSnapshot? FromTeamNode(JsonNode? teamNode)
        {
            var scoreNode = teamNode?["Score"];
            if (scoreNode is null)
            {
                return null;
            }

            return new ScoreSnapshot(
                ReadInt(scoreNode["Win"]),
                ReadInt(scoreNode["Tie"]),
                ReadInt(scoreNode["GameScores"]));
        }

        public void ApplyTo(Score score)
        {
            score.Win = Win;
            score.Tie = Tie;
            score.GameScores = GameScores;
        }

        private static int ReadInt(JsonNode? node) =>
            node is JsonValue jsonValue && jsonValue.TryGetValue<int>(out var value)
                ? value
                : 0;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_remainingSeconds >= 0)
        {
            _remainingSeconds--;
            NotifyCountDownValueChanged();
        }
        else
        {
            Interlocked.Increment(ref _timerGeneration);
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
        }
    }

    public void TimerStart(int? seconds)
    {
        if (seconds == null) return;
        _remainingSeconds = (int)seconds;
        _countDownTotalSeconds = Math.Max(0, (int)seconds);
        Interlocked.Increment(ref _timerGeneration);
        _timer.Change(1000, 1000);
        NotifyCountDownValueChanged();
    }

    public void TimerStop()
    {
        _remainingSeconds = -1;
        _countDownTotalSeconds = 0;
        Interlocked.Increment(ref _timerGeneration);
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
        NotifyCountDownValueChanged();
    }

    private void NotifyCountDownValueChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RemainingSeconds)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountDownRemainingSeconds)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountDownTotalSeconds)));
        CountDownValueChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    /// <summary>
    /// 是否显示辅助特质
    /// </summary>
    private bool _isTraitVisible = true;

    public bool IsTraitVisible
    {
        get => _isTraitVisible;
        set
        {
            if (_isTraitVisible == value) return;
            var oldValue = _isTraitVisible;
            _isTraitVisible = value;
            IsTraitVisibleChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// 是否是BO3模式
    /// </summary>
    private bool _isBo3Mode;

    public bool IsBo3Mode
    {
        get => _isBo3Mode;
        set
        {
            if (_isBo3Mode == value) return;
            var oldValue = _isBo3Mode;
            _isBo3Mode = value;
            CurrentGame.ArchivedIsBo3Mode=value;
            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<bool>(this, nameof(IsBo3Mode), oldValue,
                value));
            IsBo3ModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool _isMapV2Breathing;

    /// <summary>
    /// 地图V2呼吸灯是否开启
    /// </summary>
    public bool IsMapV2Breathing
    {
        get => _isMapV2Breathing;
        set
        {
            if (_isMapV2Breathing == value) return;
            _isMapV2Breathing = value;
            foreach (var mapValue in CurrentGame.MapV2Dictionary.Values)
            {
                mapValue.IsBreathing = value;
            }

            IsMapV2BreathingChanged?.Invoke(this, EventArgs.Empty);
            PublishMapV2PickingBorderStateForAllMaps();
        }
    }

    private bool _isMapV2CampVisible;

    /// <summary>
    /// 地图V2阵营是否可见
    /// </summary>
    public bool IsMapV2CampVisible
    {
        get => _isMapV2CampVisible;
        set
        {
            if (_isMapV2CampVisible == value) return;
            _isMapV2CampVisible = value;
            IsMapV2CampVisibleChanged?.Invoke(this, EventArgs.Empty);
            foreach (var mapValue in CurrentGame.MapV2Dictionary.Values)
            {
                mapValue.IsCampVisible = value;
            }
        }
    }

    #region 事件

    /// <summary>
    /// 当前对局改变事件
    /// </summary>
    public event EventHandler? CurrentGameChanged;

    /// <summary>
    /// 当前对局进度改变事件
    /// </summary>
    public event EventHandler? GameProgressChanged;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Ban位数量改变事件
    /// </summary>
    public event EventHandler<BanCountChangedEventArgs>? BanCountChanged;

    /// <summary>
    /// 辅助特质可见性改变事件
    /// </summary>
    public event EventHandler? IsTraitVisibleChanged;

    /// <summary>
    /// BO3模式改变事件
    /// </summary>
    public event EventHandler? IsBo3ModeChanged;

    /// <summary>
    /// 倒计时剩余秒数改变事件
    /// </summary>
    public event EventHandler? CountDownValueChanged;

    /// <summary>
    /// 队伍换边事件
    /// </summary>
    public event EventHandler? TeamSwapped;

    /// <summary>
    /// 地图V2呼吸灯改变事件
    /// </summary>
    public event EventHandler? IsMapV2BreathingChanged;

    /// <summary>
    /// 地图 BP v2 选图边框状态改变事件
    /// </summary>
    public event EventHandler<MapV2PickingBorderStateChangedEventArgs>? MapV2PickingBorderStateChanged;

    /// <summary>
    /// 地图V2阵营是否可见改变事件
    /// </summary>
    public event EventHandler? IsMapV2CampVisibleChanged;

    /// <summary>
    /// 选择地图改变事件
    /// </summary>
    public event EventHandler? PickedMapChanged;

    /// <summary>
    /// 地图禁用状态改变事件（MapV2）
    /// </summary>
    public event EventHandler? MapV2BannedChanged;

    #endregion

    private class CharacterIdentityJsonConverter : JsonConverter<Character>
    {
        private readonly IDictionary<string, Character> _surDict;
        private readonly IDictionary<string, Character> _hunDict;

        public CharacterIdentityJsonConverter(IDictionary<string, Character> surDict,
            IDictionary<string, Character> hunDict)
        {
            _surDict = surDict;
            _hunDict = hunDict;
        }

        public override Character? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return null;

            using var jsonDoc = JsonDocument.ParseValue(ref reader);
            var root = jsonDoc.RootElement;

            if(root.TryGetProperty("Camp",out var campProp)&&root.TryGetProperty("Name",out var nameProp))
            {
                var camp=ReadCamp(campProp);var name=nameProp.GetString();
                var dict=camp==Camp.Sur?_surDict:_hunDict;
                string? id=root.TryGetProperty("ImageFileName",out var imageProp)?imageProp.GetString():null;
                // The resource ID is stable across zh/en/ja. Never substitute a same-named different ID.
                if(!string.IsNullOrWhiteSpace(id))
                {
                    var matches=dict.Values.Where(c=>string.Equals(c.ImageFileName,id,StringComparison.Ordinal)).ToArray();
                    if(matches.Length==1)return matches[0];
                    var exact=matches.FirstOrDefault(c=>string.Equals(c.Name,name,StringComparison.Ordinal));
                    if(exact is not null)return exact;
                }
                else if(!string.IsNullOrWhiteSpace(name)&&dict.TryGetValue(name,out var fromName))return fromName;
            }

            // Fallback: manually construct
            var nameFallback = root.GetProperty("Name").GetString() ?? string.Empty;
            var campFallback = ReadCamp(root.GetProperty("Camp"));
            var imageFileName = root.TryGetProperty("ImageFileName",out var idProp)?idProp.GetString()??string.Empty:string.Empty;

            string? abbrev = null;
            if (root.TryGetProperty("Abbrev", out var abbrevProp))
                abbrev = abbrevProp.GetString();

            string? fullSpell = null;
            if (root.TryGetProperty("FullSpell", out var fullSpellProp))
                fullSpell = fullSpellProp.GetString();

            return new Character(nameFallback, campFallback, imageFileName, abbrev, fullSpell);
        }

        public override void Write(Utf8JsonWriter writer, Character value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("Name", value.Name);
            writer.WriteString("Camp", value.Camp.ToString());
            writer.WriteString("ImageFileName", value.ImageFileName);
            writer.WriteEndObject();
        }

        private static Camp ReadCamp(JsonElement element) =>
            element.ValueKind == JsonValueKind.String && Enum.TryParse<Camp>(element.GetString(), true, out var camp) && Enum.IsDefined(camp)
            ? camp : element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number) && Enum.IsDefined((Camp)number)
            ? (Camp)number : throw new JsonException("Invalid camp.");
    }

    private Task RunOnOwnerAsync(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatch(() => { try { action(); done.SetResult(); } catch(Exception ex) { done.SetException(ex); } });
        return done.Task;
    }

    public void Dispose()
    {
        Interlocked.Increment(ref _timerGeneration);
        _timer.Dispose();
        Settings.PropertyChanged -= OnSettingsPropertyChanged;
        UnsubscribeCurrentGameRelatedEvents(CurrentGame);
        CurrentGame.DetachLiveSubscriptions();
    }
}
