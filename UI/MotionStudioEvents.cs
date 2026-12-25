// Original WPF behavior event/event payload contracts, statically wired for Native AOT.
using neo_bpsys_wpf.Core.Events;
using neo_bpsys_wpf.Core.Models;
using NeoBPSys.AwAUI.Frontend;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView {
 // Explicitly gate expensive payload snapshots and WebSocket tasks. The timer can tick
 // with no live output or no matching event subscription, in which case no dispatch occurs.
 (bool Native,bool Web) BehaviorEventDestinations(string eventType)=>
  (FrontedBehaviorRuntime.HasEventSubscribers(eventType),HasWebBehaviorSubscriber(eventType));
 void PublishMotionEvent(string eventType,Func<IReadOnlyDictionary<string,object?>> payload){
  var destinations=BehaviorEventDestinations(eventType);
  if(!destinations.Native&&!destinations.Web)return;
  PublishMotionEvent(eventType,payload(),destinations);
 }
 void PublishMotionEvent(string eventType,IReadOnlyDictionary<string,object?> payload,(bool Native,bool Web) destinations){
  if(destinations.Native)FrontedBehaviorRuntime.Publish(eventType,payload,"AwAUI");
  if(destinations.Web)_=WebDispatchNativeBehaviorAsync(eventType,payload,"AwAUI");
 }
 void SubscribeMotionBehaviorEvents(){
  // Preserve the original UI state notifications; all other subscribers only forward typed behavior events.
  shared.CountDownValueChanged+=(_,_)=>{
   timerValue.Value=shared.CountDownRemainingSeconds;frontChanged?.Invoke();
   const string type="SharedData.CountDownValueChanged";var destinations=BehaviorEventDestinations(type);
   if(destinations.Native||destinations.Web)PublishMotionEvent(type,new Dictionary<string,object?>{["RemainingSeconds"]=shared.RemainingSeconds,["CountDownRemainingSeconds"]=shared.CountDownRemainingSeconds,["CountDownTotalSeconds"]=shared.CountDownTotalSeconds},destinations);
  };
  shared.CurrentGameChanged+=(_,_)=>{selectorDrafts.Clear();Refresh();PublishMotionEvent("SharedData.CurrentGameChanged",()=>BehaviorGamePayload(game));};
  shared.GameProgressChanged+=(_,_)=>{Refresh();PublishMotionEvent("SharedData.GameProgressChanged",()=>new Dictionary<string,object?>{["GameProgress"]=game.GameProgress.ToString()});};
  shared.IsBo3ModeChanged+=(_,_)=>{isBo3.Value=shared.IsBo3Mode;Refresh();PublishMotionEvent("SharedData.IsBo3ModeChanged",()=>new Dictionary<string,object?>{["IsBo3Mode"]=shared.IsBo3Mode});};
  shared.BanCountChanged+=(_,e)=>{Refresh();PublishMotionEvent("SharedData.BanCountChanged",()=>new Dictionary<string,object?>{["ListName"]=e.BanListName.ToString(),["Count"]=e.Index});};
  shared.IsTraitVisibleChanged+=(_,_)=>{Refresh();PublishMotionEvent("SharedData.IsTraitVisibleChanged",()=>new Dictionary<string,object?>{["IsTraitVisible"]=shared.IsTraitVisible});};
  shared.TeamSwapped+=(_,_)=>PublishMotionEvent("SharedData.TeamSwapped",()=>new Dictionary<string,object?>());
  shared.IsMapV2BreathingChanged+=(_,_)=>PublishMotionEvent("SharedData.IsMapV2BreathingChanged",()=>new Dictionary<string,object?>{["IsMapV2Breathing"]=shared.IsMapV2Breathing});
  shared.IsMapV2CampVisibleChanged+=(_,_)=>PublishMotionEvent("SharedData.IsMapV2CampVisibleChanged",()=>new Dictionary<string,object?>{["IsMapV2CampVisible"]=shared.IsMapV2CampVisible});
  shared.PickedMapChanged+=(_,_)=>PublishMotionEvent("SharedData.PickedMapChanged",()=>new Dictionary<string,object?>{["PickedMap"]=game.PickedMap?.ToString()});
  shared.MapV2BannedChanged+=(_,_)=>PublishMotionEvent("SharedData.MapV2BannedChanged",()=>BehaviorGamePayload(game));
  shared.MapV2PickingBorderStateChanged+=(_,e)=>PublishMotionEvent("MapV2.PickingBorderStateChanged",()=>new Dictionary<string,object?>{["MapKey"]=e.MapKey,["IsMapV2Breathing"]=e.IsMapV2Breathing,["IsMapBanned"]=e.IsMapBanned,["IsPickingBorderVisible"]=e.IsPickingBorderVisible});
  selection.CharacterSelected+=(_,e)=>PublishMotionEvent("Selection.CharacterSelected",()=>new Dictionary<string,object?>{["Camp"]=e.Camp.ToString(),["Index"]=e.PlayerIndex});
  selection.CharacterBanned+=(_,e)=>PublishMotionEvent("Selection.CharacterBanned",()=>new Dictionary<string,object?>{["Camp"]=e.Camp.ToString(),["Index"]=e.Index});
  // CharacterPick / CharacterSwap are deliberately NOT re-emitted here. The authoritative
  // character transition queue already coordinates their native and browser exit/enter stages.
  guidance.GuidanceStateChanged+=(_,e)=>{guidanceStep.Value=guidance.GetRuntimeSnapshot().IsStarted?guidance.GetRuntimeSnapshot().CurrentStepIndex:-1;Refresh();PublishMotionEvent("Guidance.StateChanged",()=>new Dictionary<string,object?>{["IsStarted"]=e.IsStarted});};
  guidance.GuidanceStarted+=(_,e)=>PublishMotionEvent("Guidance.Started",()=>new Dictionary<string,object?>{["IsStarted"]=e.IsStarted});
  guidance.GuidanceStopped+=(_,e)=>PublishMotionEvent("Guidance.Stopped",()=>BehaviorGuidanceStatePayload(e,true));
  guidance.GuidanceCancelled+=(_,e)=>PublishMotionEvent("Guidance.Cancelled",()=>BehaviorGuidanceStatePayload(e,false));
  guidance.GuidanceStepChanged+=(_,e)=>{guidanceStep.Value=guidance.GetRuntimeSnapshot().CurrentStepIndex;PublishMotionEvent("Guidance.StepChanged",()=>BehaviorGuidanceStepPayload(e));Refresh();};
 }
 static IReadOnlyDictionary<string,object?> BehaviorGuidanceStepPayload(GameGuidanceStepChangedEventArgs e)=>new Dictionary<string,object?>{
  ["StepIndex"]=e.StepIndex,["Action"]=e.Action.ToString(),["Indexes"]=e.Indexes?.ToArray()??Array.Empty<int>(),["IndexesText"]=e.IndexesText,["Index"]=e.FirstIndex,["Time"]=e.Time,
  ["PreviousStepIndex"]=e.PreviousStepIndex,["PreviousAction"]=e.PreviousAction?.ToString(),["PreviousIndexes"]=e.PreviousIndexes?.ToArray()??Array.Empty<int>(),["PreviousIndexesText"]=e.PreviousIndexesText,["PreviousIndex"]=e.PreviousFirstIndex,["PreviousTime"]=e.PreviousTime};
 static IReadOnlyDictionary<string,object?> BehaviorGuidanceStatePayload(GameGuidanceStateChangedEventArgs e,bool includeStarted){
  var result=new Dictionary<string,object?>{["Reason"]=e.Reason,["Time"]=e.Time,["PreviousStepIndex"]=e.PreviousStepIndex,["PreviousAction"]=e.PreviousAction?.ToString(),["PreviousIndexes"]=e.PreviousIndexes?.ToArray()??Array.Empty<int>(),["PreviousIndexesText"]=e.PreviousIndexesText};
  if(includeStarted)result["IsStarted"]=e.IsStarted;
  return result;
 }
 // The original event exposes a Game object. Never reflect/serialize the live object:
 // expose an explicit snapshot of safe public match properties, without image paths,
 // arbitrary members, file locations, or private roster content.
 static IReadOnlyDictionary<string,object?> BehaviorGamePayload(Game source){
  var snapshot=new Dictionary<string,object?>{["Guid"]=source.Guid.ToString("D"),["StartTime"]=source.StartTime.ToString("O",CultureInfo.InvariantCulture),["GameProgress"]=source.GameProgress.ToString(),["PickedMap"]=source.PickedMap?.ToString(),["BannedMap"]=source.BannedMap?.ToString(),["ArchivedIsBo3Mode"]=source.ArchivedIsBo3Mode,
   ["SurTeam"]=new Dictionary<string,object?>{["Name"]=source.SurTeam.Name,["TeamType"]=source.SurTeam.TeamType.ToString(),["Camp"]=source.SurTeam.Camp?.ToString()},
   ["HunTeam"]=new Dictionary<string,object?>{["Name"]=source.HunTeam.Name,["TeamType"]=source.HunTeam.TeamType.ToString(),["Camp"]=source.HunTeam.Camp?.ToString()},
   ["MapV2Dictionary"]=source.MapV2Dictionary.ToDictionary(x=>x.Key,x=>(object?)new Dictionary<string,object?>{["MapName"]=x.Value.MapName?.ToString(),["IsPicked"]=x.Value.IsPicked,["IsBanned"]=x.Value.IsBanned,["IsGloballyDisabled"]=x.Value.IsGloballyDisabled,["IsCampVisible"]=x.Value.IsCampVisible,["IsBreathing"]=x.Value.IsBreathing},StringComparer.Ordinal)};
  var result=new Dictionary<string,object?>{["Game"]=snapshot};
  // Existing native expression resolver accepts exact dotted payload keys. Supply only
  // these static snapshot fields (the browser also receives the structured Game value).
  foreach(var pair in snapshot)if(pair.Value is not IReadOnlyDictionary<string,object?>)result["Game."+pair.Key]=pair.Value;
  return result;
 }
}

