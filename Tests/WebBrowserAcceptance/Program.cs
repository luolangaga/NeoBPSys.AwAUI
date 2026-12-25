using System.Text.Json.Nodes;
using System.Security.Cryptography;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models.ScoreSystem;
using NeoBPSys.WebStream;

if(args.Length!=3)throw new ArgumentException("resources, sidecar exe, isolated fixture directory required");
string root=Path.GetFullPath(args[0]),fixture=Path.GetFullPath(args[2]);Directory.CreateDirectory(fixture);
ImageHelper.ResourceRoot=root;
using var shared=new PortableSharedDataService(new Settings(),root);
using var score=new PortableMatchScoreService(shared);
var selection=new PortableCharacterSelectionService(shared);
var archive=new PortableMatchArchiveService(shared);
var survivors=shared.SurCharaDict.Values.Where(c=>c.HalfImage is not null&&File.Exists(c.HalfImage.FilePath)).Take(3).ToArray();
var hunter=shared.HunCharaDict.Values.First(c=>c.HalfImage is not null&&File.Exists(c.HalfImage.FilePath));
if(survivors.Length<3)throw new InvalidDataException("Original survivor assets missing.");
shared.HomeTeam.Name="Fixture Home";shared.AwayTeam.Name="Fixture Away";
shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
await selection.SelectSurvivorAsync(0,survivors[0],false,true);await selection.SelectHunterAsync(hunter,false,true);
shared.CurrentGame.SurPlayerList[0].Talent.BorrowedTime=true;shared.CurrentGame.HunPlayer.Talent.Detention=true;
var windows=Directory.EnumerateFiles(Path.Combine(root,"FrontedLayouts"),"*.json").Select(file=>{
    string key=Path.GetFileNameWithoutExtension(file);
    var behaviorPath=Path.Combine(root,"FrontedBehaviors",key+".behaviors.json");
    return new WebSnapshotBuilder.Window(key,key,JsonNode.Parse(File.ReadAllText(file))!.AsObject(),
        File.Exists(behaviorPath)?JsonNode.Parse(File.ReadAllText(behaviorPath))!.AsObject():null);
}).ToArray();
var fonts=Path.Combine(Path.GetDirectoryName(root)!,"Assets","Fonts");
string? Resource(string reference){
    var file=reference.Split('#')[0];
    if(file.StartsWith("Resources/",StringComparison.OrdinalIgnoreCase))return Path.Combine(root,"bpui",file[10..]);
    if(file.StartsWith("pack://",StringComparison.OrdinalIgnoreCase)&&Directory.Exists(fonts)){
        string family=reference.Split('#').Last();
        return Directory.EnumerateFiles(fonts).FirstOrDefault(x=>Path.GetFileNameWithoutExtension(x).Replace(" ","").Contains(family.Replace(" ",""),StringComparison.OrdinalIgnoreCase));
    }
    return null;
}
var bootstrap=WebSnapshotBuilder.Build(windows,"original-browser-fixture",1,Resource,root,"zh-CN",[fonts]);
await using var web=new WebStreamClient();
await web.StartAsync(args[1],0);
int clients=0;
var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
web.MessageReceived+=m=>{
    if(m["type"]?.GetValue<string>()=="bootstrap.applied")ready.TrySetResult();
    if(m["type"]?.GetValue<string>()=="sidecar.clientsChanged")Interlocked.Exchange(ref clients,m["payload"]?["count"]?.GetValue<int>()??0);
};
await web.SendAsync("bootstrap.replace",bootstrap);await ready.Task.WaitAsync(TimeSpan.FromSeconds(12));
long sequence=0;
JsonObject Resolved(string kind,JsonNode? value)=>new(){["Kind"]=kind,["State"]=value is null?"null":"resolved",["Value"]=value};
JsonObject Asset(AssetImage? asset)
{
    if(asset is null||!File.Exists(asset.FilePath))return Resolved("null",null);
    var bytes=File.ReadAllBytes(asset.FilePath);string token=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    string mime=Path.GetExtension(asset.FilePath).ToLowerInvariant()==".png"?"image/png":"image/jpeg";
    return new(){["Kind"]="asset",["State"]="resolved",["Asset"]=new JsonObject{["Kind"]="image",["SourceKind"]="local",["Token"]=token,["Revision"]=token,["Url"]="data:"+mime+";base64,"+Convert.ToBase64String(bytes),["ContentType"]=mime,["Grayscale"]=asset.Grayscale}};
}
JsonObject Snapshot(){
    var g=shared.CurrentGame;var s=g.MatchScore;var v=new JsonObject();
    void T(string p,string? x)=>v[p]=Resolved("string",JsonValue.Create(x));void N(string p,int x)=>v[p]=Resolved("number",JsonValue.Create(x));
    T("CurrentGame.SurTeam.Name",g.SurTeam.Name);T("CurrentGame.HunTeam.Name",g.HunTeam.Name);T("HomeTeam.Name",shared.HomeTeam.Name);T("AwayTeam.Name",shared.AwayTeam.Name);
    T("CurrentGame.MatchScore.CurrentSurTeamMajorText",s.CurrentSurTeamMajorText);T("CurrentGame.MatchScore.CurrentHunTeamMajorText",s.CurrentHunTeamMajorText);
    T("CurrentGame.MatchScore.CurrentSurTeamMinorScoreText",s.CurrentSurTeamMinorScoreText);T("CurrentGame.MatchScore.CurrentHunTeamMinorScoreText",s.CurrentHunTeamMinorScoreText);
    T("CurrentGame.MatchScore.CurrentSurTeamMinorHalfScoreText",s.CurrentSurTeamMinorHalfScoreText);T("CurrentGame.MatchScore.CurrentHunTeamMinorHalfScoreText",s.CurrentHunTeamMinorHalfScoreText);
    T("CurrentGame.MatchScore.CurrentSurTeamTotalMinorScore",s.CurrentSurTeamTotalMinorScore.ToString());T("CurrentGame.MatchScore.CurrentHunTeamTotalMinorScore",s.CurrentHunTeamTotalMinorScore.ToString());
    N("CurrentGame.MatchScore.HomeTotalMinorScore",s.HomeTotalMinorScore);N("CurrentGame.MatchScore.AwayTotalMinorScore",s.AwayTotalMinorScore);
    N("CurrentGame.MatchScore.CurrentSurTeamMajorWin",s.CurrentSurTeamMajorWin);N("CurrentGame.MatchScore.CurrentHunTeamMajorWin",s.CurrentHunTeamMajorWin);
    N("CurrentGame.MatchScore.CurrentSurTeamMajorTie",s.CurrentSurTeamMajorTie);N("CurrentGame.MatchScore.CurrentHunTeamMajorTie",s.CurrentHunTeamMajorTie);
    T("RemainingSeconds","30");v["IsBo3Mode"]=Resolved("boolean",JsonValue.Create(shared.IsBo3Mode));
    for(int i=0;i<4;i++){
        string p=$"CurrentGame.SurPlayerList[{i}]";var player=g.SurPlayerList[i];
        T(p+".Member.Name",i==0?"Fixture survivor":"Fixture "+i);
        v[p+".PictureShown"]=Asset(player.PictureShown);v[p+".PictureShownWithFullCharacter"]=Asset(player.PictureShownWithFullCharacter);v[p+".PictureShownHeader"]=Asset(player.PictureShownHeader);
    }
    T("CurrentGame.HunPlayer.Member.Name","Fixture hunter");v["CurrentGame.HunPlayer.PictureShown"]=Asset(g.HunPlayer.PictureShown);v["CurrentGame.HunPlayer.PictureShownWithFullCharacter"]=Asset(g.HunPlayer.PictureShownWithFullCharacter);v["CurrentGame.HunPlayer.PictureShownHeader"]=Asset(g.HunPlayer.PictureShownHeader);
    foreach(var (key,map) in g.MapV2Dictionary)
    {
        var result=Asset(map.ImageSource);foreach(var w in windows)if(w.Layout?["ControlLayout"]?["Controls"] is JsonObject controls)
            foreach(var pair in controls)if(pair.Value?["MapKey"]?.GetValue<string>()==key)
                v["control:"+w.Type+":"+pair.Key]=Resolved("mapV2Display",new JsonObject{["MapKey"]=key,["MapDisplayName"]=key,["TeamName"]=map.OperationTeam?.Name,["MapImage"]=result["Asset"]?.DeepClone(),["IsBanned"]=map.IsBanned,["IsPicked"]=map.IsPicked,["IsCampVisible"]=map.IsCampVisible});
    }
    foreach(var w in windows)if(w.Layout?["ControlLayout"]?["Controls"] is JsonObject controls)
        foreach(var pair in controls)
            if(pair.Value?["ControlType"]?.GetValue<string>()=="LocalizedText")
            {
                var id="control:"+w.Type+":"+pair.Key;
                v[id]=Resolved("localizedControl",new JsonObject{["ControlId"]=id,["DisplayText"]=pair.Value?["FallbackText"]?.GetValue<string>()??""});
            }
            else if(pair.Value?["ControlType"]?.GetValue<string>()=="TalentTraitDisplay")
            {
                var icons=new JsonArray();string kind=pair.Value["DisplayKind"]?.GetValue<string>()??"";
                int index=pair.Value["PlayerIndex"]?.GetValue<int>()??0;
                if(kind=="SurvivorTalent"&&g.SurPlayerList[index].Talent.BorrowedTime&&Asset(ImageHelper.GetTalentImageSource(Camp.Sur,"BorrowedTime",false))["Asset"] is {} a)icons.Add(a.DeepClone());
                if(kind=="HunterTalent"&&g.HunPlayer.Talent.Detention&&Asset(ImageHelper.GetTalentImageSource(Camp.Hun,"Detention",false))["Asset"] is {} h)icons.Add(h.DeepClone());
                v["control:"+w.Type+":"+pair.Key]=Resolved("talentTraitDisplay",new JsonObject{["Assets"]=icons});
            }
            else if(pair.Value?["ControlType"]?.GetValue<string>()=="GlobalScoreRow")
            {
                var cells=new JsonObject();var team=Enum.Parse<TeamType>(pair.Value["TeamType"]!.GetValue<string>());
                foreach(var cell in pair.Value["Cells"]!.AsArray())
                {
                    string id=cell!["Id"]!.GetValue<string>();
                    var number=cell["GameNumber"]!.GetValue<int>();var kind=Enum.Parse<ScoreGameKind>(cell["GameKind"]!.GetValue<string>());var half=Enum.Parse<ScoreHalfKind>(cell["HalfKind"]!.GetValue<string>());
                    var gameScore=s.Games.FirstOrDefault(x=>x.Key==new ScoreGameKey(number,kind));
                    var recorded=half==ScoreHalfKind.FirstHalf?gameScore?.FirstHalf:gameScore?.SecondHalf;
                    string value=recorded?.Result is null?"-":(team==TeamType.HomeTeam?recorded.HomeMinorScore:recorded.AwayMinorScore)?.ToString()??"-";
                    string? camp=recorded?.Result is null?null:recorded.SurTeamTypeWhenRecorded==team?"Sur":"Hun";
                    cells[id]=new JsonObject{["Text"]=value,["Camp"]=camp};
                }
                v["control:"+w.Type+":"+pair.Key]=Resolved("globalScoreRow",new JsonObject{["Cells"]=cells});
            }
            else if(pair.Value?["ControlType"]?.GetValue<string>()=="GameProgressText")
                v["control:"+w.Type+":"+pair.Key]=Resolved("gameProgressDisplay",new JsonObject{["FullText"]="Fixture game",["GameText"]="Game 1",["HalfText"]="Half",["IsValid"]=true,["IsFree"]=false,["IsCjkCulture"]=false});
    return new(){["SchemaVersion"]=2,["Generation"]=1,["Sequence"]=++sequence,["LocalizationRevision"]=1,["Values"]=v};
}
async Task Sync(){var snapshot=Snapshot();await web.SendAsync("runtime.authoritative",snapshot);await web.SendAsync("runtime.snapshot",snapshot);}
await Sync();
Console.WriteLine(new JsonObject{["address"]=web.BrowserAddress?.ToString(),["windows"]=new JsonArray(windows.Select(w=>(JsonNode?)w.Type).ToArray()),["initialCharacter"]=survivors[0].Name,["nextCharacter"]=survivors[1].Name}.ToJsonString());
string? saved=null;
while(await Console.In.ReadLineAsync() is {} command){
    if(command=="quit")break;
    try{
        switch(command){
            case "pick":await selection.SelectSurvivorAsync(0,survivors[1],false,true);break;
            case "score":score.SetCurrentHalfResult(GameResult.Escape4);break;
            case "swap":shared.CurrentGame.Swap();shared.CurrentGame.GameProgress=GameProgress.Game1SecondHalf;score.SetCurrentHalfResult(GameResult.Out3);break;
            case "save":saved=await archive.SaveGameInfoAsync(fixture);break;
            case "mutate":shared.CurrentGame.SurTeam.Name="Temporary";await selection.SelectSurvivorAsync(0,survivors[2],false,true);break;
            case "reopen":if(saved is null)throw new Exception("No saved fixture.");await archive.ImportGameInfoAsync(saved);break;
            case "clients":Console.WriteLine(new JsonObject{["clients"]=Volatile.Read(ref clients)}.ToJsonString());continue;
            default:throw new Exception("Unknown fixture action.");
        }
        await Sync();
        Console.WriteLine(new JsonObject{["ok"]=true,["sequence"]=sequence,["home"]=score.Current.HomeTotalMinorScore,["away"]=score.Current.AwayTotalMinorScore,["sur"]=shared.CurrentGame.SurTeam.Name}.ToJsonString());
    }catch(Exception ex){Console.WriteLine(new JsonObject{["error"]=ex.Message}.ToJsonString());}
}
