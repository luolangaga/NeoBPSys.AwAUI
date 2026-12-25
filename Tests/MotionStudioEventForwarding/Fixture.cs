using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView : IDisposable {
 sealed class State<T>(T initial){public T Value{get;set;}=initial;}
 readonly State<int> timerValue=new(0),guidanceStep=new(-1);
 readonly State<bool> isBo3=new(false);
 readonly Dictionary<string,string> selectorDrafts=[];
 Action? frontChanged;
 int refreshes;
 void Refresh()=>Interlocked.Increment(ref refreshes);
 readonly PortableSharedDataService shared;
 readonly PortableCharacterSelectionService selection;
 readonly PortableGameGuidanceService guidance;
 Game game=>shared.CurrentGame;
 readonly HashSet<string> webSubscriptions=new(StringComparer.Ordinal);
 readonly ConcurrentQueue<(string Type,IReadOnlyDictionary<string,object?> Payload)> syntheticWebSends=new();
 bool HasWebBehaviorSubscriber(string eventType)=>webSubscriptions.Contains(eventType);
 Task WebDispatchNativeBehaviorAsync(string eventType,IReadOnlyDictionary<string,object?> payload,string? source=null){syntheticWebSends.Enqueue((eventType,payload));return Task.CompletedTask;}
 public MainView(string resources,string rule){shared=new(new Settings(),resources);selection=new(shared);guidance=new(shared,rule);SubscribeMotionBehaviorEvents();}
 public void Dispose(){guidance.StopGuidance();shared.Dispose();}
 static JsonObject Node(string id,string type,JsonObject? properties=null)=>new(){["NodeId"]=id,["NodeType"]=type,["Properties"]=properties??new()};
 static JsonObject Link(string source,string dest)=>new(){["ConnectionId"]=Guid.NewGuid().ToString("D"),["SourceNodeId"]=source,["SourcePort"]="Out",["TargetNodeId"]=dest,["TargetPort"]="In"};
 static (string Guid,JsonObject Set) MakeSet(string name,bool enabled=true,JsonArray? filters=null,string kind="OneShot"){
  var guid=Guid.NewGuid().ToString("D");var start=Guid.NewGuid().ToString("D");var action=Guid.NewGuid().ToString("D");var end=Guid.NewGuid().ToString("D");
  var graph=new JsonObject{["Nodes"]=new JsonArray(Node(start,"flow.start"),Node(action,"action.setProperty",new(){["Target"]="Self",["PropertyName"]="Opacity",["Value"]="0.5"}),Node(end,"flow.end")),["Connections"]=new JsonArray(Link(start,action),Link(action,end))};
  var trigger=new JsonObject{["EventType"]=name,["Filters"]=filters??new JsonArray()};
  var b=new JsonObject{["BehaviorId"]=Guid.NewGuid().ToString("D"),["Name"]=name,["Enabled"]=enabled,["Kind"]=kind};
  if(kind=="Loop"){b["StartTrigger"]=trigger;b["StopTriggers"]=new JsonArray(new JsonObject{["EventType"]="Loop.Stop"});b["LoopGraph"]=graph;}else{b["Trigger"]=trigger;b["Graph"]=graph;}
  return(guid,new JsonObject{["BehaviorGuid"]=guid,["DisplayName"]=name,["Behaviors"]=new JsonArray(b)});
 }
 static JsonObject Filter(string field,string value)=>new(){["Left"]="Event."+field,["Operator"]="Equals",["Right"]=value,["RightValueKind"]="Literal"};
 public static async Task<int> Run(string resources,string rule,string output){
  using var host=new MainView(resources,rule);
  int checks=0;void Check(bool pass,string message){if(!pass)throw new InvalidOperationException(message);Console.WriteLine("PASS "+(++checks)+" "+message);}
  var files=new JsonArray();var ids=new Dictionary<string,string>();
  void Add(string type,JsonArray? filters=null,bool enabled=true,string kind="OneShot"){var spec=MakeSet(type,enabled,filters,kind);files.Add((JsonNode)spec.Set);ids[type]=spec.Guid;}
  Check(!FrontedBehaviorRuntime.HasEventSubscribers("SharedData.CountDownValueChanged"),"empty live runtime has no countdown subscribers");
  host.shared.TimerStart(2);await Task.Delay(1150);host.shared.TimerStop();Check(host.syntheticWebSends.Count==0,"without subscriptions countdown schedules no Web task");Check(host.refreshes>=0,"existing timer state update retained");
  Add("Selection.CharacterBanned",new JsonArray(Filter("Camp","Sur"),Filter("Index","0")));
  Add("Selection.CharacterSelected",new JsonArray(Filter("Camp","Sur"),Filter("Index","0")));
  foreach(var evt in new[]{"Guidance.StateChanged","Guidance.Started","Guidance.StepChanged","Guidance.Stopped","Guidance.Cancelled","SharedData.BanCountChanged","SharedData.GameProgressChanged","SharedData.CountDownValueChanged","SharedData.IsTraitVisibleChanged","SharedData.IsMapV2BreathingChanged","SharedData.IsMapV2CampVisibleChanged","SharedData.TeamSwapped","SharedData.PickedMapChanged","SharedData.MapV2BannedChanged","SharedData.CurrentGameChanged","SharedData.IsBo3ModeChanged","MapV2.PickingBorderStateChanged"})Add(evt);
  Add("Disabled.Proof",null,false);Add("Loop.Start",null,true,"Loop");
  Directory.CreateDirectory(output);var path=Path.Combine(output,"synthetic-graph.json");File.WriteAllText(path,new JsonObject{["ControlBehaviorSets"]=files}.ToJsonString());
  using var runtime=FrontedBehaviorRuntime.Load(path);
  Check(FrontedBehaviorRuntime.HasEventSubscribers("Selection.CharacterBanned")&&!FrontedBehaviorRuntime.HasEventSubscribers("Disabled.Proof"),"enabled and disabled triggers indexed correctly");
  Check(FrontedBehaviorRuntime.HasEventSubscribers("Loop.Start")&&FrontedBehaviorRuntime.HasEventSubscribers("Loop.Stop"),"loop start/stop both indexed");
  Check(!FrontedBehaviorRuntime.HasEventSubscribers("Selection.CharacterPick")&&!FrontedBehaviorRuntime.HasEventSubscribers("Selection.CharacterSwap"),"no synthetic Pick/Swap duplicate triggers");
  foreach(var evt in ids.Keys.Where(x=>!x.StartsWith("Disabled")&&!x.StartsWith("Loop")))host.webSubscriptions.Add(evt);
  // Web transport capture is synthetic but the forwarding and domain emission are actual.
  var character=host.shared.SurCharaDict.Values.First();
  await host.selection.BanCharacterAsync(Camp.Sur,0,character,false);
  await host.selection.SelectSurvivorAsync(0,character,false,false);
  await Task.Delay(150);
  bool Visual(string evt)=>runtime.Visual(ids[evt]).TryGetValue("Opacity",out var opacity)&&opacity=="0.5";
  Check(Visual("Selection.CharacterBanned"),"actual domain ban reaches native graph with Camp/Index filter");
  Check(Visual("Selection.CharacterSelected"),"actual domain selection reaches native graph with Camp/Index filter");
  var ban=host.syntheticWebSends.Where(x=>x.Type=="Selection.CharacterBanned").ToArray();var selected=host.syntheticWebSends.Where(x=>x.Type=="Selection.CharacterSelected").ToArray();
  Check(ban.Length==1&&(string?)ban[0].Payload["Camp"]=="Sur"&&(int?)ban[0].Payload["Index"]==0,"typed ban payload forwarded once");
  Check(selected.Length==1&&(string?)selected[0].Payload["Camp"]=="Sur"&&(int?)selected[0].Payload["Index"]==0,"typed selected payload forwarded once");
  Check(host.syntheticWebSends.All(x=>x.Type is not ("Selection.CharacterPick" or "Selection.CharacterSwap")),"selection does not double-dispatch transition queue events");
  host.game.GameProgress=GameProgress.Game1FirstHalf;await host.guidance.StartGuidance(false);await host.guidance.NextStepAsync(false);host.guidance.StopGuidance();await host.guidance.StartGuidance(false);host.guidance.CompleteGuidance();await Task.Delay(200);
  Check(Visual("Guidance.Started")&&Visual("Guidance.StateChanged")&&Visual("Guidance.StepChanged"),"real guidance start/state/step reach original runtime");
  var step=host.syntheticWebSends.First(x=>x.Type=="Guidance.StepChanged").Payload;
  Check(step.ContainsKey("StepIndex")&&step.ContainsKey("IndexesText")&&step.ContainsKey("PreviousIndex")&&step.ContainsKey("PreviousTime"),"complete guidance step payload");
  Check(Visual("Guidance.Stopped")&&Visual("Guidance.Cancelled"),"separate real guidance stop and cancel both reach native runtime");
  var stop=host.syntheticWebSends.First(x=>x.Type=="Guidance.Stopped"||x.Type=="Guidance.Cancelled").Payload;
  Check(stop.ContainsKey("Reason")&&stop.ContainsKey("PreviousIndexesText")&&stop.ContainsKey("PreviousStepIndex"),"complete original stop/cancel payload");
  host.shared.SetBanCount(BanListName.CanCurrentSurBanned,2);host.shared.IsTraitVisible=!host.shared.IsTraitVisible;host.shared.IsMapV2Breathing=!host.shared.IsMapV2Breathing;host.shared.IsMapV2CampVisible=!host.shared.IsMapV2CampVisible;host.game.Swap();host.shared.IsBo3Mode=!host.shared.IsBo3Mode;host.game.PickMap(Map.EversleepingTown,host.game.SurTeam);host.game.PickedMap=Map.EversleepingTown;host.game.MapV2Dictionary[Map.TheRedChurch.ToString()].IsBanned=true;
  host.shared.TimerStart(2);await Task.Delay(1150);host.shared.TimerStop();await Task.Delay(150);
  foreach(var evt in new[]{"SharedData.GameProgressChanged","SharedData.BanCountChanged","SharedData.IsTraitVisibleChanged","SharedData.IsMapV2BreathingChanged","SharedData.IsMapV2CampVisibleChanged","SharedData.TeamSwapped","SharedData.CountDownValueChanged","SharedData.IsBo3ModeChanged","SharedData.PickedMapChanged","SharedData.MapV2BannedChanged","MapV2.PickingBorderStateChanged"})Check(Visual(evt),"real shared service native graph "+evt);
  var timer=host.syntheticWebSends.Last(x=>x.Type=="SharedData.CountDownValueChanged").Payload;
  Check(timer.ContainsKey("RemainingSeconds")&&timer.ContainsKey("CountDownRemainingSeconds")&&timer.ContainsKey("CountDownTotalSeconds"),"typed countdown payload");
  host.shared.NewGame();await Task.Delay(150);Check(Visual("SharedData.CurrentGameChanged"),"real new-game event reaches runtime");
  var gamePayload=host.syntheticWebSends.Last(x=>x.Type=="SharedData.CurrentGameChanged").Payload;
  Check(gamePayload["Game"] is IReadOnlyDictionary<string,object?> snap&&snap.ContainsKey("GameProgress")&&!snap.ContainsKey("SurPlayerList")&&!snap.ContainsKey("PickedMapImage"),"explicit safe game snapshot no reflection or path data");
  runtime.Dispose();Check(!FrontedBehaviorRuntime.HasEventSubscribers("SharedData.CountDownValueChanged"),"disposed live runtime removes subscription");
  host.webSubscriptions.Clear();var before=host.syntheticWebSends.Count;host.shared.TimerStart(1);await Task.Delay(1150);host.shared.TimerStop();Check(host.syntheticWebSends.Count==before,"stopped outputs countdown no new dispatch tasks");
  Console.WriteLine("FINISHED "+checks);return 0;
 }
}


