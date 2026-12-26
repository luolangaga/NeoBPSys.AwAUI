using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.Core.Enums;
using NeoBPSys.AwAUI.Frontend;
using NeoBPSys.AwAUI.Ocr;
using System.Text.RegularExpressions;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 // Explicit service context. It can never use live match/score/selection or broadcast
 // tutorial values to an active live frontend. The existing UI is reused, not cloned.
 bool originalTourActive;
 bool OriginalTourActive=>originalTourActive;
 PortableGameGuidanceService? isolatedTourGuidance;
 PortableMatchArchiveService? isolatedTourArchive;
 readonly Dictionary<string,Window> isolatedTourFrontWindows=new(StringComparer.Ordinal);
 readonly Dictionary<string,FrontedLayout> isolatedTourEditedLayouts=new(StringComparer.Ordinal);
 Action? isolatedTourFrontChanged;
 Window? isolatedTourBehaviorWindow,isolatedTourAnimationWindow,isolatedTourRegionWindow;
 string? originalTourTeamPicker;
 bool originalTourSavedBo3,originalTourSavedReselect,originalTourSavedRecord,originalTourSavedShowRegions;
 SmartBpRecognitionRegion originalTourSavedRegion;
 string? originalTourSavedPage;
 string? originalTourScratch;
 bool CanBeginOriginalTourSandbox()=>originalTourActive||!(liveFrontWindows.Count>0||modalOpen.Peek()||webStream is not null||webBusy.Peek()||nativeDesignerWindow is not null||motionStudioWindow is not null||motionPreviewWindow is not null||liveGuidance.IsGuidanceStarted||liveShared.CountDownRemainingSeconds>0||ocrBusy.Peek()||ocrAutoApply.Peek()||previewCaptureRunning.Peek()||forceSyncBusy.Peek());
 bool BeginOriginalTourSandbox()
 {
  if(originalTourActive)return true;
  if(!CanBeginOriginalTourSandbox()){Report("请先结束正在使用的比赛引导、前台/网页直播、采集或编辑窗口，再开始隔离练习。现有比赛不会被修改。");return false;}
  if(tourSandbox is null)return false;
  originalTourSavedBo3=isBo3.Peek();originalTourSavedReselect=allowReselect.Peek();originalTourSavedRecord=recordGlobal.Peek();originalTourSavedPage=page.Peek();originalTourSavedShowRegions=showOcrRegions.Peek();originalTourSavedRegion=editedOcrRegion.Peek();
  tourSandbox.Shared.Settings.Language=liveShared.Settings.Language;
  isolatedTourGuidance=new(tourSandbox.Shared,Path.Combine(Path.GetDirectoryName(ResourceRoot)!,"GameRule.json"),action=>PostOriginalTourUi(()=>{if(originalTourActive)NavigateGuidanceAction(action);}),Report,key=>AppLocale.Key(key,key));
  isolatedTourArchive=new(tourSandbox.Shared);
  originalTourScratch=Path.Combine(Path.GetTempPath(),"NeoBPSys-Tour-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(originalTourScratch);
  isolatedTourOcrProfile=SmartBpNativeService.ReadDefaultLayout();originalTourActive=true;
  isBo3.Value=false;allowReselect.Value=false;recordGlobal.Value=true;timerValue.Value=0;guidanceStep.Value=-1;
  tourSandbox.Shared.CurrentGameChanged+=OnOriginalTourGameChanged;
  tourSandbox.Shared.GameProgressChanged+=OnOriginalTourProgressChanged;
  tourSandbox.Shared.CountDownValueChanged+=OnOriginalTourTimer;
  isolatedTourGuidance.GuidanceStateChanged+=OnOriginalTourGuidanceState;
  isolatedTourGuidance.GuidanceStepChanged+=OnOriginalTourGuidanceStep;
  selectorDrafts.Clear();ReloadCharacters();Refresh();return true;
 }
 void OnOriginalTourGameChanged(object? sender,EventArgs e){if(!originalTourActive)return;selectorDrafts.Clear();Refresh();}
 void OnOriginalTourProgressChanged(object? sender,EventArgs e){if(!originalTourActive)return;Refresh();}
 void OnOriginalTourTimer(object? sender,EventArgs e){if(!originalTourActive)return;PostOriginalTourUi(()=>{if(originalTourActive){timerValue.Value=shared.CountDownRemainingSeconds;Refresh();}});}
 void OnOriginalTourGuidanceState(object? sender,neo_bpsys_wpf.Core.Events.GameGuidanceStateChangedEventArgs e){if(originalTourActive)PostOriginalTourUi(()=>{if(originalTourActive){guidanceStep.Value=guidance.GetRuntimeSnapshot().IsStarted?guidance.GetRuntimeSnapshot().CurrentStepIndex:-1;Refresh();OriginalTourSignal(e.IsStarted?"GameGuidanceStarted":"GameGuidanceStopped");}});}
 void OnOriginalTourGuidanceStep(object? sender,neo_bpsys_wpf.Core.Events.GameGuidanceStepChangedEventArgs e){if(originalTourActive)PostOriginalTourUi(()=>{if(originalTourActive){guidanceStep.Value=guidance.GetRuntimeSnapshot().CurrentStepIndex;Refresh();}});}
 void PostOriginalTourUi(Action action){if(Root?.Host?.Dispatcher is {} d){if(d.CheckAccess())action();else d.Post(action);}else action();}
 void EndOriginalTourSandbox()
 {
  if(!originalTourActive)return;
  if(tourSandbox is {} sandbox){sandbox.Shared.CurrentGameChanged-=OnOriginalTourGameChanged;sandbox.Shared.GameProgressChanged-=OnOriginalTourProgressChanged;sandbox.Shared.CountDownValueChanged-=OnOriginalTourTimer;sandbox.Shared.TimerStop();}
  if(isolatedTourGuidance is {} g){g.GuidanceStateChanged-=OnOriginalTourGuidanceState;g.GuidanceStepChanged-=OnOriginalTourGuidanceStep;if(g.IsGuidanceStarted)g.StopGuidance();}
  foreach(var w in isolatedTourFrontWindows.Values.ToArray())try{FrontedWindowHost.Close(w);}catch{}isolatedTourFrontWindows.Clear();
  try{isolatedTourRegionWindow?.Close();}catch{}isolatedTourRegionWindow=null;try{isolatedTourAnimationWindow?.Close();}catch{}try{isolatedTourBehaviorWindow?.Close();}catch{}isolatedTourAnimationWindow=null;isolatedTourBehaviorWindow=null;
  if(nativeDesignerWindow?.Content is DesignerContentHost host)host.DiscardTutorialWindow();
  isolatedTourFrontChanged=null;isolatedTourEditedLayouts.Clear();isolatedTourArchive=null;isolatedTourGuidance=null;originalTourTeamPicker=null;
  originalTourActive=false;isolatedTourOcrProfile=null;showOcrRegions.Value=originalTourSavedShowRegions;SelectOcrRegion(originalTourSavedRegion);
  isBo3.Value=originalTourSavedBo3;allowReselect.Value=originalTourSavedReselect;recordGlobal.Value=originalTourSavedRecord;
  timerValue.Value=liveShared.CountDownRemainingSeconds;guidanceStep.Value=liveGuidance.GetRuntimeSnapshot().CurrentStepIndex;
  selectorDrafts.Clear();ReloadCharacters();if(originalTourSavedPage is {} previous)Go(previous,false);originalTourSavedPage=null;Refresh();
  // Scratch is a unique temp dir and remains distinct from every user package.
  originalTourScratch=null;
 }
 bool OriginalTourSignal(string signal){if(!originalTourActive)return false;var context=tourSandbox;PostOriginalTourUi(()=>{if(originalTourActive&&ReferenceEquals(context,tourSandbox)){NotifyTourSignal(signal);}});return true;}
 FrontedLayout OriginalTourLayout(string key)=>isolatedTourEditedLayouts.TryGetValue(key,out var layout)?layout:FrontedLayout.Load(LayoutFile(key),isBo3.Value);
 string CommitOriginalTourLayout(string key,FrontedLayout layout)
 {
  if(!originalTourActive||originalTourScratch is null||!WindowTypes.Any(w=>w.Key==key))throw new InvalidOperationException("Tutorial layout is unavailable.");
  string path=Path.Combine(originalTourScratch,key+"-"+Guid.NewGuid().ToString("N")+".json");new FrontedDesignerDocument(layout).SaveNew(path);isolatedTourEditedLayouts[key]=layout;
  if(isolatedTourFrontWindows.TryGetValue(key,out var w)){if(!FrontedWindowHost.Reload(w,layout,new(ResourceRoot),Path.Combine(ResourceRoot,"FrontedBehaviors",key+".behaviors.json"))){FrontedWindowHost.Close(w);isolatedTourFrontWindows.Remove(key);OpenOriginalTourFront(key);}}
  Refresh();return path;
 }
 void OpenOriginalTourFront(string key){
  if(!OriginalTourActive||!WindowTypes.Any(w=>w.Key==key))return;
  if(isolatedTourFrontWindows.TryGetValue(key,out var existing)){FrontedWindowHost.Show(existing);Refresh();if(key=="BpWindow")OriginalTourSignal("BpWindowOpened");return;}
  var w=FrontedWindowHost.Open(OriginalTourLayout(key),new FrontedResourceResolver(ResourceRoot),Bindings,activate:!NeoApplication.CaptureTest,behaviorPath:Path.Combine(ResourceRoot,"FrontedBehaviors",key+".behaviors.json"),positionOverride:NeoApplication.CaptureTest?new Point(-6500,-4500):null,visibilityChanged:Refresh);
  TrackFrontWindow(key,w);Refresh();if(key=="BpWindow")OriginalTourSignal("BpWindowOpened");
 }
 void OpenOriginalTourTeamExample(neo_bpsys_wpf.Core.Models.Team team){
  if(!OriginalTourActive||tourSandbox is null||!ReferenceEquals(team,tourSandbox.Shared.HomeTeam)&&!ReferenceEquals(team,tourSandbox.Shared.AwayTeam))return;
  var owner=team.TeamType==TeamType.HomeTeam?"Home":"Away";
  if(originalTourTeamPicker!=null&&originalTourTeamPicker!=owner){Report("请选择当前教程指定队伍的示例文件");return;}
  var directory=Path.Combine(ResourceRoot,"Examples");var examples=Directory.Exists(directory)?Directory.EnumerateFiles(directory,"*.json",SearchOption.TopDirectoryOnly).Where(x=>new FileInfo(x).Length<1024*1024).ToArray():[];
  ShowModal(()=>Box("column",new Node[]{Tx("选择原版教程示例 JSON","heading"),Tx("仅导入软件自带示例，不访问您真实的队伍资料。")}.Concat(examples.Select((path,i)=>(Node)TourTarget(Btn(Path.GetFileName(path),()=>ApplyOriginalTourTeamExample(team,path)),"OriginalTourExample-"+i))).Append(Btn("取消",CloseModal)).ToArray()));
 }
 void ApplyOriginalTourTeamExample(neo_bpsys_wpf.Core.Models.Team team,string path){
  if(!OriginalTourActive||tourSandbox is null||!ReferenceEquals(team,tourSandbox.Shared.HomeTeam)&&!ReferenceEquals(team,tourSandbox.Shared.AwayTeam))return;
  var allowed=Path.GetFullPath(Path.Combine(ResourceRoot,"Examples"));var candidate=Path.GetFullPath(path);
  if(!string.Equals(Path.GetDirectoryName(candidate),allowed,StringComparison.OrdinalIgnoreCase)||!File.Exists(candidate)||!string.Equals(Path.GetExtension(candidate),".json",StringComparison.OrdinalIgnoreCase)||new FileInfo(candidate).Length>=1024*1024)return;
  var parsed=GameJson.ReadTeam(File.ReadAllText(candidate));parsed.ImageUri="";foreach(var member in parsed.SurMemberList.Concat(parsed.HunMemberList))member.ImageUri=null;team.ImportTeamInfo(parsed);dataTeamNameDrafts.Remove(team);dataTeamColorDrafts.Remove(team);originalTourTeamPicker=null;CloseModal();Refresh();
  OriginalTourSignal(team.TeamType==TeamType.HomeTeam?"TeamJsonImported.Home":"TeamJsonImported.Away");
 }
 string OriginalTourOwner(PortableTourStep step)=>tourCatalog?.Packages.FirstOrDefault(p=>p.Steps.Any(x=>ReferenceEquals(x,step)||x.TitleKey==step.TitleKey&&x.Source==step.Source))?.Owner??"MainWindow";
 UIRoot? OriginalTourTargetRoot(PortableTourStep step)
 {
  var owner=OriginalTourOwner(step);
  return owner switch{
   "FrontedDesignerWindow"=>nativeDesignerWindow?.Host?.Root,
   "BehaviorPanelView"=>isolatedTourBehaviorWindow?.Host?.Root,
   "FrontedBehaviorAnimationEditorWindow"=>isolatedTourAnimationWindow?.Host?.Root,
   "RegionEditorWindow"=>isolatedTourRegionWindow?.Host?.Root,
   _=>Root
  };
 }
 Element? ResolveOriginalTourTarget(UIRoot root,PortableTourStep step)
 {
  if(string.IsNullOrWhiteSpace(step.Target)||step.TargetKind=="None")return null;
  if(step.TargetKind=="Navigation"){
   string? route=TourPage("MainWindow",step.Target);var item=navItems?.FirstOrDefault(x=>Equals(x.Tag,route));
   return item is null?null:FindTourElement(root.RootElement,e=>e.HasClass("fl-nav-row")&&e.GetAttribute("aria-label")==item.Content);
  }
  if(step.TargetKind=="DescendantType"&&step.Target=="FirstBanSurvivorSelectorHost"){
   return FindTourElement(root.RootElement,e=>e.Id=="SurC0CharacterSelector");
  }
  if(step.TargetKind=="ElementTag"&&step.Target=="BpWindow")return FindTourElement(root.RootElement,e=>e.Id=="FrontWindow-BpWindow");
  return FindTourElement(root.RootElement,e=>e.Id==step.Target);
 }
 async Task<T> OriginalTourUiAsync<T>(Func<T> work,CancellationToken ct)
 {
  ct.ThrowIfCancellationRequested();
  if(Root?.Host?.Dispatcher is not {} dispatcher)throw new InvalidOperationException("Tour owner unavailable.");
  if(dispatcher.CheckAccess())return work();
  var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
  dispatcher.Post(()=>{try{ct.ThrowIfCancellationRequested();completion.TrySetResult(work());}catch(Exception e){completion.TrySetException(e);}});
  return await completion.Task.WaitAsync(ct);
 }
 async Task<bool> ExecuteOriginalTourActionsAsync(PortableTourStep step,bool pre,CancellationToken ct)
 {
  if(pre){
   bool ready=await OriginalTourUiAsync(()=>{
    var owner=OriginalTourOwner(step);
    if(step.TargetKind!="Navigation"){
     var route=step.Target is "MapBanOperationBorder" or "MapSelectorPanel"?"map":owner=="MainWindow"?null:TourPage(owner,step.Target);
     if(owner=="FrontedLayoutPackagesView")GoFrontTab(1,false);else if(owner is "FrontedWindowsView" or "FrontManagePage")GoFrontTab(0,false);
     if(owner=="RegionEditorWindow"){route="smartbp";if(page.Peek()!=route)Go(route,false);_ = OpenOcrRegionEditorAsync();}
     if(route is not null&&page.Peek()!=route)Go(route,false);
     if((step.WaitFor.Contains("GameGuidanceStarted",StringComparer.Ordinal)||step.Target=="StartGameGuidanceButton")&&tourSandbox is { } sb){
      if(sb.Shared.CurrentGame.GameProgress==GameProgress.Free){sb.Shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;isBo3.Value=false;Refresh();}
     }
    }
    if(owner=="BehaviorPanelView"&&(isolatedTourBehaviorWindow is null||isolatedTourBehaviorWindow.IsClosed)){
     if(nativeDesignerWindow is null||nativeDesignerWindow.IsClosed)OpenNativeLayoutEditor("BpWindow");
     OpenBehaviorEditor("BpWindow",null);
    }
    if(owner=="FrontedBehaviorAnimationEditorWindow"&&(isolatedTourAnimationWindow is null||isolatedTourAnimationWindow.IsClosed)){
     OpenTourStandaloneAnimationWindow();
    }
    return owner switch{
     "FrontedDesignerWindow"=>nativeDesignerWindow is not null&&!nativeDesignerWindow.IsClosed,
     "BehaviorPanelView"=>isolatedTourBehaviorWindow is not null&&!isolatedTourBehaviorWindow.IsClosed,
     "FrontedBehaviorAnimationEditorWindow"=>isolatedTourAnimationWindow is not null&&!isolatedTourAnimationWindow.IsClosed,
     _=>true
    };
   },ct);
   if(!ready)return false;await AwaitOriginalTourLayout(ct);
  }
  foreach(var action in pre?step.PreActions:step.PostActions)
  {
   ct.ThrowIfCancellationRequested();
   if(action.Contains("Delay(",StringComparison.Ordinal)){var match=Regex.Match(action,@"Delay\((\d+)\)");if(!match.Success)return false;await Task.Delay(Math.Clamp(int.Parse(match.Groups[1].Value),0,20000),ct);continue;}
   if(action.Contains("WaitForDispatcherIdle",StringComparison.Ordinal)){await AwaitOriginalTourLayout(ct);continue;}
   if(action.Contains("SmoothScrollTo",StringComparison.Ordinal)||action.Contains("IntoViewAction",StringComparison.Ordinal)||action.Contains("ScrollDesignerPropertyPanel",StringComparison.Ordinal)){
    if(!await RevealOriginalTourTargetAsync(step,ct)&&!step.AllowMissingTarget)return false;continue;
   }
   if(action.Contains("SetExamplesJsonPickerHintAction",StringComparison.Ordinal)){await OriginalTourUiAsync(()=>{originalTourTeamPicker=action.Contains("SetAway",StringComparison.Ordinal)?"Away":"Home";return true;},ct);continue;}
   if(action.Contains("MoveToStepAsync",StringComparison.Ordinal)){
    var match=Regex.Match(action,@"MoveToStepAsync\((\d+)\)");if(!match.Success)return false;int index=int.Parse(match.Groups[1].Value);
    var move=await OriginalTourUiAsync(async ()=>{if(!originalTourActive||!guidance.IsGuidanceStarted)return false;await guidance.MoveToStepAsync(index);return guidance.GetRuntimeSnapshot().CurrentStepIndex==index;},ct);
    if(!await move.WaitAsync(ct))return false;continue;
   }
   if(action.Contains("CompleteNavigationStepAction",StringComparison.Ordinal)){await Task.Delay(250,ct);continue;}
   if(action=="ActivateMainWindow"||action.Contains(".Activate()",StringComparison.Ordinal)){await OriginalTourUiAsync(()=>{if(!NeoApplication.CaptureTest)HostWindow?.Activate();return true;},ct);continue;}
   return false;
  }
  if(pre)await AwaitOriginalTourLayout(ct);return true;
 }
 async Task<bool> RevealOriginalTourTargetAsync(PortableTourStep step,CancellationToken ct)
 {
  // The backend deck can contain a horizontal root scroll and nested clipped panels.
  // Only vertical, scrollable ancestors are relevant to the original SmoothScrollTo.
  // Re-measure after layout: recent imports can reflow the roster cards.
  for(int attempt=0;attempt<4;attempt++){
   var result=await OriginalTourUiAsync(()=>{
    var r=OriginalTourTargetRoot(step);var target=r is null?null:ResolveOriginalTourTarget(r,step);
    if(target is null)return (Visible:false,Scroll:(ScrollController?)null,Y:0d);
    var bounds=target.GetBoundingClientRect();var clip=target.GetClippingRect();
    if(bounds.Width>0&&bounds.Height>0&&bounds.Y>=clip.Y-2&&bounds.Y+Math.Min(bounds.Height,40)<=clip.Y+clip.Height+2)return (Visible:true,Scroll:(ScrollController?)null,Y:0d);
    for(Element? ancestor=target;ancestor!=null;ancestor=ancestor.Parent)if(ancestor.GetScrollContainer() is {} scroll&&scroll.MaxOffset.Y>0.5f){
     double y=Math.Clamp(scroll.OffsetY+bounds.Y-clip.Y-8,0,scroll.MaxOffset.Y);return (Visible:false,Scroll:(ScrollController?)scroll,Y:y);
    }
    return (Visible:false,Scroll:(ScrollController?)null,Y:0d);
   },ct);
   if(result.Visible)return true;if(result.Scroll is null)return false;
   var task=await OriginalTourUiAsync(()=>result.Scroll.ScrollTo(result.Scroll.OffsetX,result.Y),ct);await task.WaitAsync(ct);
   await AwaitOriginalTourLayout(ct);await Task.Delay(90,ct);
  }
  return await OriginalTourUiAsync(()=>{var root=OriginalTourTargetRoot(step);var e=root is null?null:ResolveOriginalTourTarget(root,step);if(e is null)return false;var b=e.GetBoundingClientRect();var c=e.GetClippingRect();return b.Y>=c.Y-2&&b.Y+Math.Min(b.Height,40)<=c.Y+c.Height+2;},ct);
 }
 async Task AwaitOriginalTourLayout(CancellationToken ct)
 {
  if(Root?.Host?.Dispatcher is not {} d)return;
  var completion=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  d.Post(()=>{Root?.RunFrame();completion.TrySetResult();});
  await completion.Task.WaitAsync(TimeSpan.FromSeconds(3),ct);
 }
}
