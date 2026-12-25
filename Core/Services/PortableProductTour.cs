using System.Text.Json;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;

namespace neo_bpsys_wpf.Core.Services;

public sealed record PortableTourStep(string Kind,string TitleKey,string TextKey,string? Speaker,string Target,
    string TargetKind,string Interaction,string[] WaitFor,string Source)
{
    public string Placement {get;init;}="Auto";
    public string AvatarPlacement {get;init;}="Auto";
    public string? AvatarPose {get;init;}
    public string CardOffset {get;init;}="";
    public bool AllowMissingTarget {get;init;}
    public int TimeoutMs {get;init;}=20000;
    public string ExpectedAction {get;init;}="None";
    public string[] PreActions {get;init;}=[];
    public string[] PostActions {get;init;}=[];
    public string? TargetKey {get;init;}
}
public sealed record PortableTourPackage(string Id,string Owner,string Page,int Version,PortableTourStep[] Steps,string SourceFile)
{
    public int Sequence {get;init;}
    public string Trigger {get;init;}="EmbeddedInFlow";
}
public sealed record PortableTourFlowItem(string Kind,string Id);
public sealed record PortableTourCatalog(PortableTourPackage[] Packages,string FlowId,int FlowVersion,PortableTourFlowItem[] Flow,
    Dictionary<string,Dictionary<string,string>> Texts)
{
    public Dictionary<string,string[]> Sequences {get;init;}=[];
    public static PortableTourCatalog Load()
    {
        using var stream=typeof(PortableTourCatalog).Assembly.GetManifestResourceStream("NeoBPSys.ProductTourCatalog.json")
            ??throw new InvalidDataException("Original tutorial catalog missing.");
        return JsonSerializer.Deserialize(stream,PortableTourJsonContext.Default.PortableTourCatalog)??throw new InvalidDataException("Invalid tutorial catalog.");
    }
    public string Resolve(string language,string key)
    {
        if(string.IsNullOrEmpty(key))return "";
        return Texts.TryGetValue(language,out var texts)&&texts.TryGetValue(key,out var value)?value:
            Texts.TryGetValue("zh-CN",out var fallback)&&fallback.TryGetValue(key,out value)?value:key;
    }
    public IReadOnlyList<(string PackageId,PortableTourStep Step)> ExpandFirstRun()
    {
        var result=new List<(string,PortableTourStep)>();
        foreach(var item in Flow)
        {
            if(item.Kind=="package") { var p=Packages.First(x=>x.Id==item.Id);result.AddRange(p.Steps.Select(step=>(p.Id,step))); }
            else if(item.Kind=="dialogue")result.Add((FlowId,new("dialogue","",item.Id,"","","None","BlockAll",[],item.Id)));
            else if(item.Kind=="action")result.Add((FlowId,new("action","","",null,"","None","BlockAll",[],item.Id){PreActions=[item.Id]}));
        }
        return result;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<PortableTourCompletionKind>))]
public enum PortableTourCompletionKind { Completed,CoveredByFlow }
public sealed class PortableTourCompletion
{
    public int Version {get;set;}
    public PortableTourCompletionKind CompletionKind {get;set;}
    public string? SourceFlowId {get;set;}
    public DateTimeOffset CompletedAt {get;set;}=DateTimeOffset.UtcNow;
}
/// <summary>Original completion keys plus explicit reviewed/skipped state so unsupported practice is not falsely completed.</summary>
public sealed class PortableTourState
{
    public int SchemaVersion {get;set;}=1;
    public Dictionary<string,PortableTourCompletion> CompletedFlows {get;set;}=[];
    public Dictionary<string,PortableTourCompletion> CompletedPackages {get;set;}=[];
    public HashSet<string> SkippedFlows {get;set;}=[];
    public HashSet<string> ReviewedPackages {get;set;}=[];
    public HashSet<string> ReviewedFlows {get;set;}=[];
    public Dictionary<string,int> Progress {get;set;}=[];
    public Dictionary<string,HashSet<int>> PracticedSteps {get;set;}=[];
}
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive=true,WriteIndented=true)]
[JsonSerializable(typeof(PortableTourCatalog))]
[JsonSerializable(typeof(PortableTourState))]
internal partial class PortableTourJsonContext:JsonSerializerContext {}
public sealed class PortableTourStateStore(string? statePath=null)
{
    private readonly string _path=Path.GetFullPath(statePath??Path.Combine(AppConstants.AppDataPath,"TutorialState.json"));
    private readonly SemaphoreSlim _gate=new(1,1);
    public async Task<PortableTourState> LoadAsync(CancellationToken token=default)
    {
        if(!File.Exists(_path))return new();
        if(new FileInfo(_path).Length>1024*1024)throw new InvalidDataException("Tutorial state too large.");
        var state=JsonSerializer.Deserialize(await File.ReadAllTextAsync(_path,token),PortableTourJsonContext.Default.PortableTourState)??new();
        if(state.SchemaVersion!=1)throw new InvalidDataException("Unsupported tutorial state version; original preserved.");
        return state;
    }
    public async Task SaveAsync(PortableTourState state,CancellationToken token=default)
    {
        string json=JsonSerializer.Serialize(state,PortableTourJsonContext.Default.PortableTourState);
        await _gate.WaitAsync(token);string? temporary=null;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            temporary=_path+"."+Guid.NewGuid().ToString("N")+".tmp";
            await File.WriteAllTextAsync(temporary,json,token);
            File.Move(temporary,_path,true);
        } finally {if(temporary is not null&&File.Exists(temporary))File.Delete(temporary);_gate.Release();}
    }
    public Task ResetAsync(CancellationToken token=default)=>SaveAsync(new(),token);
}
/// <summary>Separate context for guided exercises; never references the live game's service.</summary>
public sealed class PortableTutorialSandbox : IDisposable
{
    public PortableSharedDataService Shared {get;}
    public PortableCharacterSelectionService Selection {get;}
    public PortableMatchScoreService Score {get;}
    public PortableGameGuidanceService Guidance {get;}
    public PortableTutorialSandbox(string resourceRoot,string gameRulePath)
    {
        Shared=new(new Settings(),resourceRoot); Selection=new(Shared);Score=new(Shared);Guidance=new(Shared,gameRulePath);
    }
    public async Task<bool> PracticeAsync(string signal)
    {
        switch(signal)
        {
            case "TeamNameConfirmed":Shared.HomeTeam.Name="Tutorial Home";return true;
            case "TeamJsonImported.Home":case "TeamJsonImported.Away":
                var team=signal.EndsWith(".Home",StringComparison.Ordinal)?Shared.HomeTeam:Shared.AwayTeam;
                var synthetic=new Team(team.Camp??Camp.Sur,team.TeamType){Name=signal.EndsWith(".Home",StringComparison.Ordinal)?"Tutorial Home":"Tutorial Away"};
                for(int i=0;i<synthetic.SurMemberList.Count;i++){synthetic.SurMemberList[i].Name="Tutorial "+(i+1);synthetic.SurMemberList[i].IsOnField=true;}
                if(synthetic.HunMemberList.Count>0){synthetic.HunMemberList[0].Name="Tutorial Hunter";synthetic.HunMemberList[0].IsOnField=true;}
                team.ImportTeamInfo(GameJson.ReadTeam(GameJson.WriteTeam(synthetic)));return true;
            case "GameProgressSelected.Bo1FirstHalf":Shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;return true;
            case "GameGuidanceStarted":
                if(Shared.CurrentGame.GameProgress==GameProgress.Free)Shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
                await Guidance.StartGuidance(false);return Guidance.IsGuidanceStarted;
            case "GuidanceNextClicked":
                if(!Guidance.IsGuidanceStarted)return false;
                var before=Guidance.GetRuntimeSnapshot().CurrentStepIndex;
                await Guidance.NextStepAsync(false);return Guidance.GetRuntimeSnapshot().CurrentStepIndex!=before;
            case "CharacterSelector.SearchCommitted":
                var first=Shared.SurCharaDict.Values.FirstOrDefault();return first is not null&&Selection.ResolveCharacterDetailed(first.Name,Camp.Sur).IsAutoApplySafe;
            case "CharacterSelector.SelectionConfirmed":
                var survivor=Shared.SurCharaDict.Values.FirstOrDefault();if(survivor is null)return false;
                await Selection.BanCharacterAsync(Camp.Sur,0,survivor,false);return true;
            case "PickSurvivorSlotsCompleted":
                var picks=Shared.SurCharaDict.Values.Take(4).ToArray();if(picks.Length!=4)return false;
                for(int i=0;i<picks.Length;i++)await Selection.SelectSurvivorAsync(i,picks[i],false,true);return true;
            case "GameGuidanceStopped":
                if(Guidance.IsGuidanceStarted)Guidance.StopGuidance();Shared.TimerStop();return true;
            case "ScoreChanged":if(Score.IsFreeMode)Score.ApplyFreeResultPreset(GameResult.Tie);else Score.SetCurrentHalfResult(GameResult.Tie);return true;
            case "NewGameCreated":case "GameGuidance.NextGameClicked":Shared.NewGame();return true;
            default:return false;
        }
    }
    public void Dispose(){Score.Dispose();Shared.Dispose();}
}
