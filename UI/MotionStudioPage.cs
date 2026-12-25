using AwAUI.Platform;
using AwAUI;
using AwAUI.UI;
using F=AwA.FluentUI;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;
using neo_bpsys_wpf.MotionStudio.Models;
using neo_bpsys_wpf.MotionStudio.Services;
using System.Text.Json.Nodes;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView {
 Window? motionStudioWindow,motionPreviewWindow;
 string? motionPreviewFile;
 MotionStudioPanel? motionStudioPanel;
 MotionHistory MotionHistoryStore=>new(Path.Combine(AppConstants.AppDataPath,"BuiltInExtensions","MotionStudio"));
 sealed record MotionHostData(string PackageRoot,string PackageId,string WindowKey,string Layout,string Behavior,bool Bo3);
 MotionHostData ReadMotionData(string key){
  var path=packageDir.Peek();var pkg=string.IsNullOrWhiteSpace(path)?null:FrontedPackage.LoadDirectory(path);
  var layout=LoadEditedLayout(key,pkg).Raw.GetRawText();
  var behavior=EditedBehaviorPath(key,pkg) is {} file?File.ReadAllText(file):MotionWorkspace.EmptyBehavior(key);
  return new(path,pkg?.PackageId??"builtin",key,layout,behavior,isBo3.Peek());
 }
 void WriteMotionData(MotionHostData before,string layout,string behavior,MotionEdit? edit){
  if(!MotionStudioExtensionEnabled)throw new InvalidOperationException("动效工坊已关闭");
  var current=ReadMotionData(before.WindowKey);
  if(current.PackageRoot!=before.PackageRoot||current.Bo3!=before.Bo3||current.Layout!=before.Layout||current.Behavior!=before.Behavior)throw new InvalidOperationException("当前布局已被修改或切换，请重新载入");
  var next=FrontedLayout.Parse(layout,before.Bo3);
  var temp=Path.Combine(Path.GetTempPath(),"NeoMotion-"+Guid.NewGuid().ToString("N")+".json");
  File.WriteAllText(temp,behavior);
  try{
   _=new NeoBPSys.AwAUI.Frontend.FrontedBehaviorDocument(temp,before.WindowKey);
   var workspace=GetWritableWorkspace(before.PackageRoot,out bool created,out var migratedScopes);
   var history=MotionHistoryStore;
   history.Save(workspace.Package.PackageId,before.WindowKey,before.Layout,before.Behavior);
   var layoutChanged=layout!=before.Layout;
   try{
    if(layoutChanged){var path=workspace.SaveWindowLayout(before.WindowKey,next,WindowTypes.Any(w=>w.Key==before.WindowKey));PointLegacyOverrideAtCanonical(before.WindowKey,workspace.Package.PackageId,path);}
    var bpath=workspace.SaveWindowBehavior(before.WindowKey,temp);
    PointLegacyOverrideAtCanonical(before.WindowKey+".behaviors",workspace.Package.PackageId,bpath);
   }catch{
    if(layoutChanged&&!created){try{workspace.SaveWindowLayout(before.WindowKey,FrontedLayout.Parse(before.Layout,before.Bo3),WindowTypes.Any(w=>w.Key==before.WindowKey));}catch{}}
    throw;
   }
   FinishPackageSave(workspace,created,before.WindowKey,migratedScopes);
   if(edit!=null)try{history.SaveParams(workspace.Package.PackageId,before.WindowKey,edit);}catch(Exception e){Report("已写入行为，参数快照失败："+e.Message);}
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 void OpenMotionStudio(){
  if(!MotionStudioExtensionEnabled)return;
  if(motionStudioWindow is {} old){old.Show();return;}
  var panel=new MotionStudioPanel(this);
  var window=new Window(new WindowOptions{Title="动效工坊 · Motion Studio",Size=new Size(1150,720),Resizable=true,MinWidth=720,MinHeight=480});
  motionStudioWindow=window;motionStudioPanel=panel;window.Content=panel;
  window.Closed+=_=>{if(ReferenceEquals(motionStudioWindow,window)){motionStudioWindow=null;motionStudioPanel=null;CloseMotionPreview();}};
  window.Show();
 }
 void CloseMotionStudio(){CloseMotionPreview();var window=motionStudioWindow;motionStudioWindow=null;motionStudioPanel=null;window?.Close();}
 void CloseMotionPreview(){var previous=motionPreviewWindow;motionPreviewWindow=null;if(previous is not null)FrontedWindowHost.Close(previous);if(motionPreviewFile is {} file){motionPreviewFile=null;if(File.Exists(file))File.Delete(file);}}
 void ShowMotionPreview(MotionHostData data,MotionEdit edit,string? camp,string? slotPath,int? slot){
  if(!MotionStudioExtensionEnabled)return;
  CloseMotionPreview();
  var pkg=string.IsNullOrWhiteSpace(data.PackageRoot)?null:FrontedPackage.LoadDirectory(data.PackageRoot);
  var preview=new DesignerPreviewState(AssetRoot);
  var behavior=JsonNode.Parse(edit.BehaviorJson)!.AsObject();var sets=behavior["ControlBehaviorSets"]!.AsArray();
  for(int i=sets.Count-1;i>=0;i--){var set=sets[i]!;if(set["BehaviorGuid"]?.ToString()!=edit.BehaviorGuid.ToString("D")){sets.RemoveAt(i);continue;}var list=set["Behaviors"]!.AsArray();for(int b=list.Count-1;b>=0;b--)if(list[b]?["BehaviorId"]?.ToString()!=edit.BehaviorId.ToString("D"))list.RemoveAt(b);}
  var layout=JsonNode.Parse(edit.LayoutJson)!.AsObject();layout["WindowSettings"]!["Topmost"]=false;
  var file=Path.Combine(Path.GetTempPath(),"NeoMotion-preview-"+Guid.NewGuid().ToString("N")+".json");File.WriteAllText(file,behavior.ToJsonString());motionPreviewFile=file;
  try{var window=FrontedWindowHost.Open(FrontedLayout.Parse(layout.ToJsonString(),data.Bo3),pkg?.CreateResourceResolver(ResourceRoot)??new FrontedResourceResolver(ResourceRoot),new FrontBindings(this,preview),activate:true,behaviorPath:file,positionOverride:NeoApplication.CaptureTest?new Point(-3200,-2200):null);
   motionPreviewWindow=window;window.Closed+=_=>{if(ReferenceEquals(window,motionPreviewWindow)){motionPreviewWindow=null;if(motionPreviewFile==file){motionPreviewFile=null;if(File.Exists(file))File.Delete(file);}}};
   var values=new Dictionary<string,object?>();if(camp!=null)values["Camp"]=camp;if(slotPath!=null&&slot.HasValue)values[slotPath.Replace("Event.","")]=slot.Value;
   FrontedWindowHost.Dispatch(window,edit.EventType,values,"MotionStudioSyntheticPreview");
  }catch{CloseMotionPreview();throw;}
 }
 sealed class MotionStudioPanel(MainView owner):Component {
  readonly MotionWorkspace compiler=new();
  readonly State<int> revision=new(0),windowIndex=new(0),targetIndex=new(0),eventIndex=new(0),presetIndex=new(0),campIndex=new(0),slotIndex=new(0),directionIndex=new(0),easeIndex=new(2),backupIndex=new(0),existingIndex=new(0);
  readonly State<string> status=new("选择窗口、控件和预设"),name=new("新建动效"),duration=new("400"),distance=new("120"),scale=new("0.82");
  readonly State<bool> fade=new(true);
  readonly string[] ev=["Selection.CharacterPick","Selection.CharacterSwap","Selection.CharacterSelected","Selection.CharacterBanned","Guidance.StateChanged","Guidance.Started","Guidance.Stopped","Guidance.Cancelled","Guidance.StepChanged","SharedData.CurrentGameChanged","SharedData.GameProgressChanged","MapV2.PickingBorderStateChanged","SharedData.IsMapV2CampVisibleChanged","SharedData.PickedMapChanged","SharedData.MapV2BannedChanged","SharedData.BanCountChanged","SharedData.IsTraitVisibleChanged","SharedData.IsBo3ModeChanged","SharedData.CountDownValueChanged","SharedData.TeamSwapped","SharedData.IsMapV2BreathingChanged"];
  readonly string[] directions=["Left","Right","Up","Down"],ease=["Linear","SineInOut","CubicOut","CubicIn","CubicInOut","BackOut"];
  MotionHostData? data;IReadOnlyList<MotionTarget> targets=[];Guid? editingId;IReadOnlyList<MotionBackup> backups=[];IReadOnlyList<(Guid Id,string Name,string Kind)> existing=[];
  protected override void OnMount(){if(Root?.Host is {} host)F.FluentControls.UseFluentUI(host);Load();}
  protected override void OnUnmount()=>owner.CloseMotionPreview();
  static int Index(int value,int count)=>Math.Clamp(value,0,Math.Max(0,count-1));
  void Run(Action action){try{if(owner.MotionStudioExtensionEnabled)action();}catch(Exception e){status.Value=e.Message;}finally{revision.Value++;}}
  void Load(){Run(()=>{var windows=owner.ActiveWindows();windowIndex.Value=Index(windowIndex.Peek(),windows.Length);data=owner.ReadMotionData(windows[windowIndex.Peek()].Key);targets=MotionWorkspace.Targets(data.Layout,data.Behavior,data.Bo3);targetIndex.Value=0;SetTarget();backups=owner.MotionHistoryStore.List(data.PackageId,data.WindowKey);backupIndex.Value=0;});}
  MotionTarget Target()=>targets[Index(targetIndex.Peek(),targets.Count)];
  void SetTarget(){editingId=null;existingIndex.Value=0;existing=targets.Count==0||data is null?[]:MotionWorkspace.Existing(data.Behavior,Target().BehaviorGuid);if(targets.Count>0){var target=Target().Key;if(target.Contains("Ban",StringComparison.OrdinalIgnoreCase))eventIndex.Value=3;else if(target.Contains("Pick",StringComparison.OrdinalIgnoreCase))eventIndex.Value=0;}presetIndex.Value=0;revision.Value++;}
  PresetItem[] AvailablePresets()=>compiler.Presets.Where(p=>p.Kind!=FrontedBehaviorKind.Transition||ev[Index(eventIndex.Peek(),ev.Length)] is "Selection.CharacterPick" or "Selection.CharacterSwap").ToArray();
  string? Camp()=>eventIndex.Peek() is 0 or 2 or 3?campIndex.Peek() switch{1=>"Sur",2=>"Hun",_=>null}:null;
  string? SlotPath()=>slotIndex.Peek()>0?eventIndex.Peek()==0?"Event.PlayerIndex":eventIndex.Peek() is 2 or 3 or 8?"Event.Index":null:null;
  int? Slot()=>SlotPath()!=null?slotIndex.Peek()-1:null;
  MotionParameters Params()=>new(){DurationMs=int.Parse(duration.Peek(),CultureInfo.InvariantCulture),DistancePx=double.Parse(distance.Peek(),CultureInfo.InvariantCulture),FromScale=double.Parse(scale.Peek(),CultureInfo.InvariantCulture),Direction=directions[Index(directionIndex.Peek(),directions.Length)],Easing=ease[Index(easeIndex.Peek(),ease.Length)],IncludeFade=fade.Peek()};
  MotionEdit Compile(){if(data is null||targets.Count==0)throw new InvalidOperationException("尚未选择控件");var a=AvailablePresets();var p=a[Index(presetIndex.Peek(),a.Length)];return compiler.Apply(data.Layout,data.Behavior,data.Bo3,Target(),p.Id,Params(),MotionWorkspace.Trigger(ev[eventIndex.Peek()],Camp(),SlotPath(),Slot()),name.Peek(),editingId);}
  void LoadExisting(){Run(()=>{if(data is null||existing.Count==0)return;var item=existing[Index(existingIndex.Peek(),existing.Count)];editingId=item.Id;name.Value=item.Name;var saved=owner.MotionHistoryStore.LoadParams(data.PackageId,data.WindowKey,item.Id);if(saved is {} p){eventIndex.Value=Index(Array.IndexOf(ev,p.EventType),ev.Length);presetIndex.Value=Index(Array.FindIndex(AvailablePresets(),x=>x.Id==p.Preset),AvailablePresets().Length);duration.Value=p.Parameters.DurationMs.ToString(CultureInfo.InvariantCulture);distance.Value=p.Parameters.DistancePx.ToString(CultureInfo.InvariantCulture);scale.Value=p.Parameters.FromScale.ToString(CultureInfo.InvariantCulture);directionIndex.Value=Index(Array.IndexOf(directions,p.Parameters.Direction),directions.Length);easeIndex.Value=Index(Array.IndexOf(ease,p.Parameters.Easing),ease.Length);fade.Value=p.Parameters.IncludeFade;var trigger=MotionWorkspace.ReadTrigger(data.Behavior,Target().BehaviorGuid,item.Id);campIndex.Value=trigger?.Filters.FirstOrDefault(x=>x.Left=="Event.Camp")?.Right switch{"Sur"=>1,"Hun"=>2,_=>0};var slot=trigger?.Filters.FirstOrDefault(x=>x.Left is "Event.Index" or "Event.PlayerIndex")?.Right;slotIndex.Value=int.TryParse(slot,out int parsedSlot)&&parsedSlot>=0&&parsedSlot<4?parsedSlot+1:0;status.Value="已恢复完整参数快照与事件筛选";}else {editingId=null;status.Value="此行为没有工坊参数快照；原图请在Designer编辑，工坊将作为新建，不会覆盖原图";}});}
  void Apply(){Run(()=>{var edit=Compile();owner.WriteMotionData(data!,edit.LayoutJson,edit.BehaviorJson,edit);var key=Target().Key;var part=Target().PartName;data=owner.ReadMotionData(data!.WindowKey);targets=MotionWorkspace.Targets(data.Layout,data.Behavior,data.Bo3);targetIndex.Value=Index(targets.ToList().FindIndex(t=>t.Key==key&&t.PartName==part),targets.Count);existing=MotionWorkspace.Existing(data.Behavior,edit.BehaviorGuid);editingId=edit.BehaviorId;existingIndex.Value=Index(existing.ToList().FindIndex(e=>e.Id==edit.BehaviorId),existing.Count);backups=owner.MotionHistoryStore.List(data.PackageId,data.WindowKey);status.Value="已写入并应用，原生Designer可编辑";});}
  void Delete(){Run(()=>{if(data is null||existing.Count==0)return;var item=existing[Index(existingIndex.Peek(),existing.Count)];var next=MotionWorkspace.Delete(data.Behavior,Target().BehaviorGuid,item.Id);owner.WriteMotionData(data,data.Layout,next,null);Load();status.Value="已删除指定行为，保留备份";});}
  void Restore(){Run(()=>{if(data is null||backups.Count==0)return;var backup=backups[Index(backupIndex.Peek(),backups.Count)];var history=owner.MotionHistoryStore;var saved=history.Restore(data.PackageId,data.WindowKey,backup);var savedParameters=history.ReadBackupParameters(data.PackageId,data.WindowKey,backup);owner.WriteMotionData(data,saved.Layout,saved.Behavior,null);history.RestoreParameters(data.PackageId,data.WindowKey,savedParameters);Load();status.Value="已还原行为和布局锚点";});}
  void Preview(){Run(()=>{var a=AvailablePresets();if(a[Index(presetIndex.Peek(),a.Length)].Kind==FrontedBehaviorKind.Transition){status.Value="转场由真实 BP 选角/换位驱动；请在比赛流程中验证";return;}owner.ShowMotionPreview(data!,Compile(),Camp(),SlotPath(),Slot());status.Value="已打开独立合成比赛预览，不影响直播";});}
  static Node TextLabel(string s)=>new Text(s){Style="font-size:13px;"};
  static Node Button(string id,string text,Action clicked,bool accent=false)=>new F.Button(text,_=>clicked()){Id=id,IsAccent=accent};
  static Node Combo(string id,string[] labels,int index,Action<int> change){var combo=new F.ComboBox(labels){Id=id,SelectedIndex=labels.Length==0?-1:Index(index,labels.Length),Style="width:100%;height:36px;"};combo.SelectedIndexChanged=i=>{if(i>=0&&i<labels.Length){combo.SelectedIndex=i;change(i);}};return combo;}
  static Node Field(string id,State<string> s)=>new FrontedInputField{TargetId=id,Value=s.Value,InputStyle="width:100%;height:36px;",Changed=v=>s.Value=v};
  static Node Slider(string id,State<string> s,double min,double max,double step){var slider=new F.Slider{Id=id,Minimum=min,Maximum=max,StepFrequency=step,Value=double.TryParse(s.Value,CultureInfo.InvariantCulture,out var v)?v:min,Style="width:100%;"};slider.ValueChanged=x=>{slider.Value=x;s.Value=x.ToString("0.##",CultureInfo.InvariantCulture);};return slider;}
  static Node Col(string title,params Node[] children)=>new Div{Style="display:flex;flex-direction:column;flex:1;min-width:0;min-height:0;overflow-y:auto;overflow-x:hidden;gap:10px;padding:16px;scrollbar-width:thin;scrollbar-color:#777 transparent;",Children=[new Text(title){Style="font-size:20px;font-weight:600;"},..children]};
  protected override Node Build(){_=revision.Value;var a=AvailablePresets();var windows=owner.ActiveWindows();var toggle=new F.ToggleSwitch{Id="MotionFade",IsOn=fade.Value,OnContent="叠加淡入",OffContent="不叠加淡入"};toggle.IsOnChanged=v=>{toggle.IsOn=v;fade.Value=v;};return new Div{Style="width:100%;height:100%;display:flex;flex-direction:column;gap:8px;overflow:hidden;",Children=[new Text("动效工坊 · Motion Studio"){Style="font-size:26px;font-weight:600;margin:18px 18px 4px;"},new Text("选对象 → 选时机 → 选效果 → 调参数 · GPL-3.0 / 4679Ender"){Style="margin:0 18px;color:#888;"},new Div{Style="flex:1;min-height:0;display:flex;flex-direction:row;",Children=[
   Col("窗口与控件",TextLabel("窗口"),Combo("MotionWindow",windows.Select(w=>w.Title).ToArray(),windowIndex.Value,i=>{windowIndex.Value=i;Load();}),TextLabel("控件 / 动画部件"),Combo("MotionTarget",targets.Select(t=>t.DisplayName+" · "+t.Key).ToArray(),targetIndex.Value,i=>{targetIndex.Value=i;SetTarget();}),Button("MotionReload","重新载入",Load)),
   Col("时机与预设",TextLabel("触发事件"),Combo("MotionEvent",ev,eventIndex.Value,i=>{eventIndex.Value=i;presetIndex.Value=0;}),TextLabel("阵营"),Combo("MotionCamp",["不限","求生者","监管者"],campIndex.Value,i=>campIndex.Value=i),TextLabel("槽位"),Combo("MotionSlot",["不限","1","2","3","4"],slotIndex.Value,i=>slotIndex.Value=i),TextLabel("预设"),Combo("MotionPreset",a.Select(x=>x.DisplayName).ToArray(),presetIndex.Value,i=>presetIndex.Value=i),TextLabel(a.Length>0?a[Index(presetIndex.Value,a.Length)].Hint:""),TextLabel("行为名称"),Field("MotionName",name),TextLabel("时长 60–5000ms"),Field("MotionDuration",duration),Slider("MotionDurationSlider",duration,80,2000,20),TextLabel("位移 px"),Field("MotionDistance",distance),Slider("MotionDistanceSlider",distance,0,600,5),TextLabel("起始/结束缩放"),Field("MotionScale",scale),Slider("MotionScaleSlider",scale,.2,1.5,.01),TextLabel("方向"),Combo("MotionDirection",directions,directionIndex.Value,i=>directionIndex.Value=i),TextLabel("缓动"),Combo("MotionEasing",ease,easeIndex.Value,i=>easeIndex.Value=i),toggle),
   Col("已有动效与备份",TextLabel("行为"),Combo("MotionExisting",existing.Select(e=>e.Name+" · "+e.Kind).ToArray(),existingIndex.Value,i=>existingIndex.Value=i),Button("MotionEdit","编辑已有动效",LoadExisting),Button("MotionNew","作为新建",()=>{editingId=null;name.Value="新建动效";revision.Value++;}),Button("MotionDelete","删除选中动效",Delete),TextLabel("最近40份修改前快照"),Combo("MotionBackup",backups.Select(b=>b.Time.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss")).ToArray(),backupIndex.Value,i=>backupIndex.Value=i),Button("MotionRestore","还原选中快照",Restore),TextLabel("来自原版 MotionStudioIDV；图文件与内置 Designer 互通。"))]},new Div{Style="display:flex;flex-direction:row;align-items:center;padding:8px 18px 14px;gap:10px;flex-shrink:0;",Children=[new Text(status.Value){Id="MotionStatus",Style="flex:1;font-size:13px;"},Button("MotionPreviewClose","关闭预览",owner.CloseMotionPreview),Button("MotionPreview","合成预览",Preview),Button("MotionApply","写入并应用",Apply,true)]}]};}
 }
}







