using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services;
using NeoBPSys.WebStream;

if(args.Length!=2)throw new ArgumentException("Specify original Resources directory and published sidecar exe.");
string resources=Path.GetFullPath(args[0]),exe=Path.GetFullPath(args[1]);
string fixture=Path.Combine(Path.GetTempPath(),"NeoBPSys-MatchWeb-Test-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(fixture);
int assertions=0; long sequence=0;
void Check(bool result,string test){if(!result)throw new Exception("FAIL "+test);Console.WriteLine("PASS "+test);assertions++;}
JsonObject Values(PortableSharedDataService service){
    var game=service.CurrentGame;
    var score=game.MatchScore;
    var values=new Dictionary<string,JsonNode?>{
        ["CurrentGame.SurPlayerList[0].Character.Name"]=JsonValue.Create(game.SurPlayerList[0].Character?.Name),
        ["CurrentGame.HunPlayer.Character.Name"]=JsonValue.Create(game.HunPlayer.Character?.Name),
        ["CurrentGame.CurrentSurBannedList[0].Name"]=JsonValue.Create(game.CurrentSurBannedList[0]?.Name),
        ["CurrentGame.SurTeam.Name"]=JsonValue.Create(game.SurTeam.Name),
        ["CurrentGame.HunTeam.Name"]=JsonValue.Create(game.HunTeam.Name),
        ["CurrentGame.MatchScore.HomeTotalMinorScore"]=JsonValue.Create(score.HomeTotalMinorScore),
        ["CurrentGame.MatchScore.AwayTotalMinorScore"]=JsonValue.Create(score.AwayTotalMinorScore),
        ["CurrentGame.MatchScore.HomeMajorText"]=JsonValue.Create(score.HomeMajorText),
        ["CurrentGame.MatchScore.AwayMajorText"]=JsonValue.Create(score.AwayMajorText),
        ["CanGlobalSurBannedList[0]"]=JsonValue.Create(service.CanGlobalSurBannedList[0]),
        ["IsBo3Mode"]=JsonValue.Create(service.IsBo3Mode)
    };
    return WebSnapshotBuilder.Runtime(1,++sequence,1,values);
}
async Task<JsonObject> Next(ClientWebSocket socket,string wanted){
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
    for(int i=0;i<30;i++){
        byte[] buffer=new byte[8192];using var body=new MemoryStream();
        WebSocketReceiveResult frame;
        do{frame=await socket.ReceiveAsync(buffer,timeout.Token);if(frame.MessageType==WebSocketMessageType.Close)throw new IOException("unexpected websocket close");body.Write(buffer,0,frame.Count);}while(!frame.EndOfMessage);
        var message=JsonNode.Parse(body.ToArray())!.AsObject();
        if(message["type"]?.GetValue<string>()==wanted)return message["payload"]!.AsObject();
    }
    throw new IOException("missing "+wanted);
}
string? Value(JsonObject snapshot,string key)=>snapshot["Values"]?[key]?["Value"]?.ToString();

try{
    ImageHelper.ResourceRoot=resources;
    var settings=new Settings{Language=LanguageKey.zh_Hans,IsRecordGlobalBan=true};
    using var shared=new PortableSharedDataService(settings,resources);
    var selection=new PortableCharacterSelectionService(shared);
    using var score=new PortableMatchScoreService(shared);
    var archive=new PortableMatchArchiveService(shared);
    var catalog=shared.SurCharaDict.Values.Take(4).ToArray();
    var hunters=shared.HunCharaDict.Values.Take(2).ToArray();
    Check(catalog.Length==4&&hunters.Length==2,"real original character catalog loaded");
    var imported=new Game(new Team(Camp.Sur,TeamType.HomeTeam){Name="Fixture Home"},new Team(Camp.Hun,TeamType.AwayTeam){Name="Fixture Away"},GameProgress.Game1FirstHalf);
    var input=Path.Combine(fixture,"synthetic-original-schema.json");
    await File.WriteAllTextAsync(input,GameJson.WriteGame(imported));
    await archive.ImportGameInfoAsync(input);
    Check(shared.CurrentGame.Guid==imported.Guid&&shared.CurrentGame.SurTeam.Name=="Fixture Home","import original-schema fixture");
    var file=await archive.SaveGameInfoAsync(fixture);
    shared.NewGame();Check(shared.CurrentGame.Guid!=imported.Guid,"new state distinct before reopen");
    await archive.ImportGameInfoAsync(file);
    Check(shared.CurrentGame.Guid==imported.Guid,"archive save and reopen");
    int selectedEvents=0;selection.CharacterSelected+=(_,_)=>selectedEvents++;
    await selection.SelectSurvivorAsync(0,catalog[0],false,true);
    await selection.SelectHunterAsync(hunters[0],false,true);
    await selection.BanCharacterAsync(Camp.Sur,0,catalog[1],false);
    Check(shared.CurrentGame.SurPlayerList[0].Character==catalog[0]&&shared.CurrentGame.HunPlayer.Character==hunters[0],"actual selection service commits survivor/hunter");
    Check(shared.CurrentGame.CurrentSurBannedList[0]==catalog[1]&&shared.CurrentGame.BpSlotCommitState.SurvivorBans[0]==BpSlotCommitState.CommittedCharacter,"actual ban commit and typed state");
    Check(shared.CurrentGame.SurTeam.GlobalBannedSurRecordList[0]==catalog[0],"actual global-ban record staged");
    shared.CurrentGame.SurTeam.UpdateGlobalBanFromRecord();
    Check(shared.CurrentGame.SurTeam.GlobalBannedSurList[0]==catalog[0],"global-ban effective list applied");
    score.SetCurrentHalfResult(GameResult.Escape4);
    Check(score.Current.HomeTotalMinorScore==5&&score.Current.AwayTotalMinorScore==0,"first half recorded 5:0");
    shared.CurrentGame.Swap();shared.CurrentGame.GameProgress=GameProgress.Game1SecondHalf;
    Check(shared.CurrentGame.SurTeam.TeamType==TeamType.AwayTeam&&shared.CurrentGame.HunTeam.TeamType==TeamType.HomeTeam,"real camp swap");
    score.SetCurrentHalfResult(GameResult.Out3);
    Check(score.Current.HomeTotalMinorScore==8&&score.Current.AwayTotalMinorScore==1&&score.Current.HomeMajorWin==1,"second half and major score settled 8:1 exactly");
    score.SetCurrentHalfResult(GameResult.Out3);
    Check(score.Current.HomeTotalMinorScore==8&&score.Current.AwayTotalMinorScore==1&&score.Current.HomeMajorWin==1,"setting same result does not duplicate score");
    shared.HomeTeam.ClearGlobalBanRecords();
    Check(shared.HomeTeam.GlobalBannedSurRecordList.All(x=>x is null)&&shared.HomeTeam.GlobalBannedSurList[0]==catalog[0],"staged records clear without erasing effective ban");
    shared.HomeTeam.GlobalBannedSurList[0]=null;shared.AwayTeam.GlobalBannedHunList[0]=null;
    Check(shared.HomeTeam.GlobalBannedSurList.All(x=>x?.ImageFileName!=catalog[0].ImageFileName)&&shared.AwayTeam.GlobalBannedHunList.All(x=>x?.ImageFileName!=hunters[0].ImageFileName)&&shared.HomeTeam.GlobalBannedSurRecordList.All(x=>x is null),"effective and staged global bans cleared");

    var windows=new[]{"BpWindow","ScoreGlobalWindow","CutSceneWindow"}.Select(key=>new WebSnapshotBuilder.Window(key,key,
        JsonNode.Parse(File.ReadAllText(Path.Combine(resources,"FrontedLayouts",key+".json")))!.AsObject(),
        File.Exists(Path.Combine(resources,"FrontedBehaviors",key+".behaviors.json"))?JsonNode.Parse(File.ReadAllText(Path.Combine(resources,"FrontedBehaviors",key+".behaviors.json")))!.AsObject():null)).ToArray();
    var bootstrap=WebSnapshotBuilder.Build(windows,"match-fixture",1,reference=>reference.StartsWith("Resources/",StringComparison.OrdinalIgnoreCase)?Path.Combine(resources,"bpui",reference.Split('#')[0][10..]):null,resources);
    await using var client=new WebStreamClient();await client.StartAsync(exe,0);
    var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    client.MessageReceived+=m=>{if(m["type"]?.GetValue<string>()=="bootstrap.applied")ready.TrySetResult(true);};
    await client.SendAsync("bootstrap.replace",bootstrap);Check(await ready.Task.WaitAsync(TimeSpan.FromSeconds(12)),"actual NativeAOT sidecar bootstrap ACK");
    await client.SendAsync("runtime.snapshot",Values(shared));
    Uri wsUri=new UriBuilder(client.BrowserAddress!){Scheme="ws",Path="/ws"}.Uri;
    using(var first=new ClientWebSocket()){
        await first.ConnectAsync(wsUri,CancellationToken.None);
        var snapshot=await Next(first,"snapshot");
        Check(Value(snapshot,"CurrentGame.MatchScore.HomeTotalMinorScore")=="8"&&Value(snapshot,"CurrentGame.SurTeam.Name")=="Fixture Away","first actual WS authoritative score and camp");
        await client.SendAsync("transition.prepare",new JsonObject{["correlationId"]="disconnect-mid-transition",["generation"]=1,["requests"]=new JsonArray()});
        var prepare=await Next(first,"transition.prepare");
        Check(prepare["correlationId"]?.GetValue<string>()=="disconnect-mid-transition","actual WS transition prepare received");
        first.Abort();
    }
    int selectionBefore=selectedEvents;
    await selection.SelectSurvivorAsync(0,catalog[2],false,true);
    score.SetCurrentHalfResult(GameResult.Out3);
    await client.SendAsync("runtime.bindingPatch",Values(shared));
    await client.SendAsync("transition.committed",new JsonObject{["correlationId"]="disconnect-mid-transition",["requiredGeneration"]=1,["requiredSequence"]=sequence});
    using(var second=new ClientWebSocket()){
        await second.ConnectAsync(wsUri,CancellationToken.None);
        var snapshot=await Next(second,"snapshot");
        Check(Value(snapshot,"CurrentGame.SurPlayerList[0].Character.Name")==catalog[2].Name,"reconnect replays latest pick after disconnected transition");
        Check(Value(snapshot,"CurrentGame.MatchScore.HomeTotalMinorScore")=="8"&&Value(snapshot,"CurrentGame.MatchScore.AwayTotalMinorScore")=="1","reconnect replays unchanged authoritative score");
        Check(snapshot["Sequence"]!.GetValue<long>()==sequence,"reconnect sequence exactly latest committed state");
        Check(selectedEvents==selectionBefore+1&&score.Current.HomeMajorWin==1,"reconnect does not replay business commits");
        second.Abort();
    }
    // The real sidecar keeps separate live-retained and authoritative reconnect snapshots.
    using(var retained=new ClientWebSocket())
    {
        await retained.ConnectAsync(wsUri,CancellationToken.None);
        var old=await Next(retained,"snapshot");
        Check(Value(old,"CurrentGame.SurPlayerList[0].Character.Name")==catalog[2].Name,"existing browser retains last presented pick");
        await selection.SelectSurvivorAsync(0,catalog[3],false,true);
        var authoritative=Values(shared);
        await client.SendAsync("runtime.authoritative",authoritative);
        using var joining=new ClientWebSocket();await joining.ConnectAsync(wsUri,CancellationToken.None);
        var latest=await Next(joining,"snapshot");
        Check(Value(latest,"CurrentGame.SurPlayerList[0].Character.Name")==catalog[3].Name,"new real WebSocket joins authoritative pick during retained transition");
        var intermediate=Values(shared);
        intermediate["Values"]!["CurrentGame.SurPlayerList[0].Character.Name"]!["Value"]=catalog[1].Name;
        await client.SendAsync("runtime.bindingPatch",intermediate);
        var retainedPatch=await Next(retained,"bindingPatch");var joiningPatch=await Next(joining,"bindingPatch");
        Check(Value(retainedPatch,"CurrentGame.SurPlayerList[0].Character.Name")==catalog[1].Name&&joiningPatch["Values"]?["CurrentGame.SurPlayerList[0].Character.Name"] is null,"real old browser sees staged pick, reconnected browser never regresses");
        await client.SendAsync("runtime.bindingPatch",Values(shared));
        var caughtUp=await Next(joining,"bindingPatch");
        Check(Value(caughtUp,"CurrentGame.SurPlayerList[0].Character.Name")==catalog[3].Name,"real reconnect resumes live updates after authority catch-up");
        joining.Abort();retained.Abort();
    }
    var after=await archive.SaveGameInfoAsync(fixture);var finalGuid=shared.CurrentGame.Guid;
    shared.NewGame();await archive.ImportGameInfoAsync(after);
    Check(shared.CurrentGame.Guid==finalGuid&&shared.CurrentGame.SurPlayerList[0].Character?.Name==catalog[3].Name&&score.Current.HomeTotalMinorScore==8&&score.Current.HomeMajorWin==1,"final archive reopens exact committed BP and score");
    Console.WriteLine($"PASS {assertions}/{assertions} real Core + NativeAOT Web integration assertions");
}finally{
    if(Directory.Exists(fixture)&&fixture.StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(fixture).StartsWith("NeoBPSys-MatchWeb-Test-"))
        Directory.Delete(fixture,true);
}
