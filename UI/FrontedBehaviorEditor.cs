using AwAUI.Platform;
using AwAUI;
using AwAUI.UI;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using System.Text.Json.Nodes;
using System.Globalization;
using F = AwA.FluentUI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 string? EditedBehaviorPath(string key,FrontedPackage? package=null)
 {
  var index=OverrideIndex(OverrideScope(key+".behaviors",package?.PackageId));
  if(File.Exists(index))try{var path=File.ReadAllText(index).Trim();if(File.Exists(path))return path;}catch(IOException){}
  var original=Path.Combine(package?.Root??ResourceRoot,"FrontedBehaviors",key+".behaviors.json");
  return File.Exists(original)?original:null;
 }
 void OpenBehaviorEditor(string key,FrontedPackage? package)
 {
  try{
   if(isolatedTourBehaviorWindow is { IsClosed: false } existingTour){existingTour.Show();existingTour.Activate();return;}
   var doc=new FrontedBehaviorDocument(OriginalTourActive?Path.Combine(ResourceRoot,"FrontedBehaviors",key+".behaviors.json"):EditedBehaviorPath(key,package),key);
   var window=new Window(new WindowOptions{Title="前台行为图 — "+key,Size=new Size(1360,840),MinWidth=1060,MinHeight=680,Resizable=true,Decorations=WindowDecorations.ExtendClientArea,ShowActivated=!NeoApplication.CaptureTest,ShowInTaskbar=!NeoApplication.CaptureTest,StartupLocation=NeoApplication.CaptureTest?WindowStartupLocation.Manual:WindowStartupLocation.CenterScreen,Position=NeoApplication.CaptureTest?new Point(-5600,-4200):null});
   var editor=new BehaviorEditor(doc,OriginalTourActive?OriginalTourLayout(key):LoadEditedLayout(key,package),key,path=>{
    if(OriginalTourActive)return;
    var index=OverrideIndex(OverrideScope(key+".behaviors",package?.PackageId));Directory.CreateDirectory(Path.GetDirectoryName(index)!);File.WriteAllText(index,path);
    InvalidateWebLayout();Report("已保存行为图；重新打开前台窗口应用。");
   },this){WindowReference=window};
   window.Content=editor;lastBehaviorEditorWindow=window;
   window.Closed+=_=>{if(ReferenceEquals(lastBehaviorEditorWindow,window))lastBehaviorEditorWindow=null;};
   if(OriginalTourActive){isolatedTourBehaviorWindow=window;window.Closed+=_=>{if(ReferenceEquals(isolatedTourBehaviorWindow,window))isolatedTourBehaviorWindow=null;};}
   window.Show();
  }catch(Exception ex){Report("行为图打开失败："+ex.Message);}
 }
 sealed partial class BehaviorEditor(FrontedBehaviorDocument doc,FrontedLayout layout,string key,Action<string> saved,MainView? owner=null):Component
 {
  public Window? WindowReference{get;set;}
  readonly State<int> revision=new(0),setIndex=new(0),behaviorIndex=new(0);
  readonly State<string> status=new("");
  readonly State<bool> showAddForm=new(false),helpDialogOpen=new(false),closePromptOpen=new(false),switchPromptOpen=new(false),triggerDialogOpen=new(false);
  string file=Path.Combine(AppConstants.AppDataPath,"CustomFrontedLayouts",key+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".behaviors.json");
  string addBehaviorName="新行为",addEventName="Guidance.StepChanged",addKind="OneShot";
  string triggerKind="Trigger",triggerDraftJson="{}",triggerDialogError="",closeDialogError="";
  int pendingSet=-1,pendingBehavior=-1;
  bool allowWindowClose;
  AnimationEditorSession? activeSession;
  int sessionSet=-1,sessionBehavior=-1,sessionGeneration;
  Func<bool>? childSave;
  Window? windowRef;

  bool IsDark=>owner?.dark.Value??true;
  string BgColor=>IsDark?"#202020":"#f3f3f3";
  string SurfaceColor=>IsDark?"#292929":"#f9f9f9";
  string CardColor=>IsDark?"#323232":"#ffffff";
  string TextColor=>IsDark?"#f2f2f2":"#161616";
  string SubTextColor=>IsDark?"#a8a8a8":"#616161";
  string BorderColor=>IsDark?"#3d3d3d":"#dedede";

  protected override void OnMount()
  {
   if(Root?.Host is {} host)F.FluentControls.UseFluentUI(host);
   windowRef=WindowReference;
   if(windowRef is {} w){w.NonClientHitTest=HitTestCaption;w.Closing+=OnWindowClosing;}
   doc.Changed+=OnDocumentChanged;
   if(owner is {} o&&Root is {} r)r.LayoutCompleted+=o.OriginalStepMeasure;
   revision.Value++;
  }
  protected override void OnUnmount()
  {
   if(windowRef is {} w){try{w.Closing-=OnWindowClosing;}catch{}w.NonClientHitTest=null;windowRef=null;}
   doc.Changed-=OnDocumentChanged;
   if(owner is {} o&&Root is {} r)r.LayoutCompleted-=o.OriginalStepMeasure;
   activeSession?.Dispose();activeSession=null;
  }
  void OnDocumentChanged(){revision.Value++;}
  WindowHitTestKind HitTestCaption(Point point){if(windowRef is not {} window||Root?.Host is not {} host)return WindowHitTestKind.Client;var size=host.Window.ClientSize;if(!window.IsMaximized){bool l=point.X<6,r=point.X>=size.Width-6,t=point.Y<6,b=point.Y>=size.Height-6;if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;}return point.Y<35&&point.X<size.Width-120?WindowHitTestKind.Caption:WindowHitTestKind.Client;}
  bool OnWindowClosing()
  {
   if(allowWindowClose||owner?.OriginalTourActive==true)return true;
   if(activeSession is { Dirty: true }){closeDialogError="";closePromptOpen.Value=true;revision.Value++;return false;}
   return true;
  }
  void Attempt(Action action){try{action();revision.Value++;}catch(Exception e){status.Value=e.Message;revision.Value++;}}
  static JsonNode? At(JsonArray? array,int index)=>array is not null&&index>=0&&index<array.Count?array[index]:null;
  static string S(FormattableString text)=>text.ToString(CultureInfo.InvariantCulture);
  static Node Col(string style,params Node[] children)=>new Div{Style=style,Children=[..children]};
  static Node RowX(string style,params Node[] children)=>new Div{Style=style,Children=[..children]};
  Node Lbl(string text,bool bold=false,string? color=null)=>new Text(text){Style=S($"font-size:{(bold?13:12)}px;{(bold?"font-weight:600;":"")}color:{color??TextColor};flex-shrink:0;line-height:20px;")};
  Node Note(string text)=>new Text(text){Style=$"font-size:11px;color:{SubTextColor};line-height:17px;"};
  Node Btn(string text,Action action,bool accent=false,string? id=null)=>new F.Button(text,_=>action()){Id=id,IsAccent=accent,Style="height:32px;flex-shrink:0;"};
  static Node DialogBody(string text)=>new Div{Style="display:flex;flex-direction:column;gap:8px;",Children=[..text.Split('\n').Where(s=>s.Length>0).Select(s=>(Node)new Text(s){Style="font-size:13px;line-height:20px;"})]};
  Node Field(string label,string value,Action<string> change,string? targetId=null)=>Col("display:flex;flex-direction:column;gap:3px;",Lbl(label),new FrontedInputField{TargetId=targetId,Value=value,InputStyle="height:32px;width:100%;font-size:12px;",Changed=change});

  AnimationEditorSession EnsureSession(int set,int behavior)
  {
   if(activeSession is null||sessionSet!=set||sessionBehavior!=behavior)
   {
    activeSession?.Dispose();
    activeSession=new AnimationEditorSession(doc,set,behavior,key);
    sessionSet=set;sessionBehavior=behavior;sessionGeneration++;
   }
   return activeSession;
  }
  void RequestSelect(int newSet,int newBeh)
  {
   int currentSet=sessionSet>=0?sessionSet:setIndex.Peek(),currentBeh=activeSession is null?behaviorIndex.Peek():sessionBehavior;
   if(activeSession is not null&&newSet==sessionSet&&newBeh==sessionBehavior)return;
   if(newSet==currentSet&&newBeh==currentBeh)return;
   if(activeSession is { Dirty: true }){pendingSet=newSet;pendingBehavior=newBeh;switchPromptOpen.Value=true;revision.Value++;return;}
   CommitSelect(newSet,newBeh);
  }
  void CommitSelect(int newSet,int newBeh)
  {
   activeSession?.Dispose();activeSession=null;sessionSet=-1;sessionBehavior=-1;
   Reactive.Batch(()=>{setIndex.Value=newSet;behaviorIndex.Value=newBeh;});
   revision.Value++;
  }
  void SaveSessionNow()
  {
   if(activeSession is null)throw new InvalidOperationException("没有正在编辑的行为会话。");
   string folder=owner?.OriginalTourActive==true?owner.originalTourScratch!:Path.Combine(AppConstants.AppDataPath,"CustomFrontedLayouts");
   folder??=Path.GetTempPath();Directory.CreateDirectory(folder);
   string target=Path.Combine(folder,key+"-"+Guid.NewGuid().ToString("N")[..8]+".behaviors.json");
   activeSession.Save(target,saved);
   file=target;status.Value="已保存行为图，重新打开前台窗口后生效";
  }
  bool SaveSessionTry(){try{SaveSessionNow();revision.Value++;return true;}catch(Exception ex){status.Value="保存失败："+ex.Message;revision.Value++;return false;}}
  void SaveFromOuter(){bool ok=childSave?.Invoke()??SaveSessionTry();status.Value=ok?"已保存行为图，重新打开前台窗口后生效":"保存失败：请检查右侧状态信息中的校验提示";revision.Value++;}

  void ConfirmAddBehavior(JsonNode? set,int s)
  {
   var session=activeSession;if(session is null||set is null)return;
   string guid=set["BehaviorGuid"]?.ToString()??"";
   if(!Guid.TryParse(guid,out _)){status.Value="当前控件缺少有效的 BehaviorGuid，无法挂载行为。";revision.Value++;return;}
   session.Document.AddBehavior(guid,set["DisplayName"]?.ToString()??("控件 "+s),addBehaviorName,addKind,addEventName);
   var addedSet=session.Document.Snapshot()["ControlBehaviorSets"]!.AsArray()[s]!.AsObject();
   int newIndex=Math.Max(0,(addedSet["Behaviors"]!.AsArray().Count)-1);
   SaveSessionNow();
   showAddForm.Value=false;
   CommitSelect(s,newIndex);
   status.Value="已新增行为“"+addBehaviorName+"”并保存";
  }

  void ApplyTriggerEdit()
  {
   if(activeSession is null)return;
   var node=JsonNode.Parse(triggerDraftJson);
   activeSession.Document.SetTrigger(sessionSet,sessionBehavior,triggerKind,node);
   status.Value="触发器已更新，点击“保存行为”应用到前台窗口";
  }

  Node LeftPanel(JsonArray? sets,JsonNode? set,JsonNode? behavior,int s,int bi)
  {
   var items=new List<Node>();
   items.Add(Lbl("目标控件",true));
   string[] setNames=sets is null?[]:sets.Select((x,i)=>x?["DisplayName"]?.ToString()??("控件 "+i)).ToArray();
   if(setNames.Length>0)
   {
    var combo=new F.ComboBox(setNames){Id="BehaviorControlCombo",SelectedIndex=Math.Clamp(s,0,setNames.Length-1),Style="height:32px;width:100%;"};
    int expected=s;
    combo.SelectedIndexChanged=i=>{combo.SelectedIndex=expected;if(i>=0&&i<setNames.Length)RequestSelect(i,0);};
    items.Add(combo);
   }
   items.Add(Lbl("行为列表（点击切换）",true));
   var behaviorNodes=new List<Node>();
   if(behavior is not null&&set?["Behaviors"] is JsonArray behaviors)
   {
    for(int i=0;i<behaviors.Count;i++)
    {
     int idx=i;var b=behaviors[i];
     string name=b?["Name"]?.ToString()??("行为 "+i),kind=b?["Kind"]?.ToString()??"OneShot";
     bool selectedItem=i==bi;
     var button=new F.Button(name,_=>RequestSelect(s,idx)){Id="BehaviorItem_"+s+"_"+i,AriaLabel=name+" · "+kind,IsAccent=selectedItem,IsSubtle=!selectedItem,Style="height:32px;width:100%;min-width:0;justify-content:flex-start;flex-shrink:0;overflow:hidden;"};
     behaviorNodes.Add(button);
    }
   }
   else behaviorNodes.Add(Note("当前控件没有已配置的行为。"));
   items.Add(TourTarget(new Div{Style="max-height:196px;min-height:84px;overflow-x:hidden;overflow-y:auto;scrollbar-width:thin;scrollbar-color:#5d6570 #232528;display:flex;flex-direction:column;gap:4px;padding:4px;border:1px solid "+BorderColor+";border-radius:6px;background:"+CardColor+";",Children=[..behaviorNodes]},"BehaviorList"));

   if(behavior is not null)
   {
    bool enabled=behavior["Enabled"]?.GetValue<bool>()??true;
    var toggle=new F.ToggleSwitch{Id="BehaviorEnabledToggle",IsOn=enabled};
    toggle.IsOnChanged=on=>{toggle.IsOn=on;if(activeSession is not null){Attempt(()=>activeSession.Document.SetEnabled(sessionSet,sessionBehavior,on));}};
    items.Add(RowX("display:flex;flex-direction:row;align-items:center;justify-content:space-between;gap:8px;",Lbl("启用此行为"),toggle));

    string chosenTrigger=behavior["TransitionTrigger"] is JsonObject?"TransitionTrigger":behavior["StartTrigger"] is JsonObject?"StartTrigger":"Trigger";
    if(behavior[chosenTrigger] is not JsonObject)chosenTrigger=behavior["Trigger"] is not null?"Trigger":behavior["TransitionTrigger"] is not null?"TransitionTrigger":"StartTrigger";
    string eventSummary=behavior[chosenTrigger]?["EventType"]?.ToString()??(behavior[chosenTrigger] is null?"未设置":behavior[chosenTrigger]!.ToJsonString());
    items.Add(Col("display:flex;flex-direction:column;gap:4px;padding:8px;border:1px solid "+BorderColor+";border-radius:6px;background:"+CardColor+";",
     Lbl("触发条件（"+chosenTrigger+"）",true),
     Note(eventSummary),
     RowX("display:flex;flex-direction:row;gap:6px;",
      Btn("编辑触发器",()=>{
       triggerKind=chosenTrigger;triggerDialogError="";
       var t=behavior[chosenTrigger];
       triggerDraftJson=t is null?"{\"EventType\":\"\"}":t.ToJsonString();
       triggerDialogOpen.Value=true;revision.Value++;
      },false,"BehaviorTriggerEditButton"),
      Btn("撤销未存",()=>{activeSession?.Document.Undo();revision.Value++;},false,"BehaviorSessionUndoButton"))));
   }

   items.Add(TourTarget(Btn("新增控件行为",()=>{showAddForm.Value=!showAddForm.Peek();revision.Value++;},false,"AddBehaviorButton"),"AddBehaviorButton"));
   if(showAddForm.Value)
   {
    string[] kinds=["OneShot","Loop","Transition"];int kindIdx=Array.IndexOf(kinds,addKind);if(kindIdx<0)kindIdx=0;
    var kindCombo=new F.ComboBox(kinds){Id="AddBehaviorKindCombo",SelectedIndex=kindIdx,Style="height:32px;width:100%;"};
    kindCombo.SelectedIndexChanged=i=>{if(i>=0&&i<kinds.Length){addKind=kinds[i];kindCombo.SelectedIndex=i;}};
    var addBox=new List<Node>
    {
     Field("行为名称",addBehaviorName,v=>addBehaviorName=v,"NewBehaviorNameInput"),
     Col("display:flex;flex-direction:column;gap:3px;",Lbl("行为类型"),kindCombo),
     Field("触发事件 EventType",addEventName,v=>addEventName=v,"NewBehaviorEventInput"),
     Btn("确认新增并保存",()=>Attempt(()=>{if(set is not null)ConfirmAddBehavior(set,s);}),true,"AddBehaviorConfirm")
    };
    items.Add(Col("display:flex;flex-direction:column;gap:7px;padding:8px;border:1px solid "+BorderColor+";border-radius:6px;background:"+CardColor+";",[..addBox]));
   }
   items.Add(Note("提示：左侧新增行为、触发器和启用状态，与中央节点图修改一起保存到行为文件。"));
   return TourTarget(new Div{Style="width:272px;flex-shrink:0;min-height:0;overflow-y:auto;scrollbar-width:thin;scrollbar-color:#5d6570 #232528;padding:10px;border-radius:8px;border:1px solid "+BorderColor+";background:"+SurfaceColor+";display:flex;flex-direction:column;gap:8px;",Children=[..items]},"BehaviorPanel");
  }

  protected override Node Build()
  {
   _=revision.Value;
   if(Root is {} themeRoot)global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(themeRoot,IsDark?global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark:global::AwAUI.Themes.Fluent.FluentThemeVariant.Light);
   var rootDoc=activeSession is null?doc.Snapshot():activeSession.Document.Snapshot();
   var sets=rootDoc["ControlBehaviorSets"] as JsonArray;
   int s=Math.Clamp(setIndex.Peek(),0,Math.Max(0,(sets?.Count??1)-1));
   var set=At(sets,s);
   int bCount=(set?["Behaviors"] as JsonArray)?.Count??0;
   int bi=Math.Clamp(behaviorIndex.Peek(),0,Math.Max(0,bCount-1));
   var behavior=At(set?["Behaviors"] as JsonArray,bi);
   AnimationEditorSession? session=null;
   if(set is not null&&behavior is not null)
   {
    if(activeSession is null||sessionSet!=s||sessionBehavior!=bi){activeSession?.Dispose();activeSession=new AnimationEditorSession(doc,s,bi,key);sessionSet=s;sessionBehavior=bi;sessionGeneration++;}
    session=activeSession;
   }

   string behaviorName=behavior?["Name"]?.ToString()??"无行为",behaviorKind=behavior?["Kind"]?.ToString()??"";
   string setName=set?["DisplayName"]?.ToString()??"未选择控件";
   string iconPath=Path.Combine(Path.GetDirectoryName(ResourceRoot)??ResourceRoot,"Assets","icon.png");
   var titleBar=new F.FluentTitleBar{Height=35,Title="前台行为图 — "+key,IconSource=File.Exists(iconPath)?ImageSource.FromFile(iconPath):null,IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",CaptionButtonWidth=36,Content=new Div{Style="flex:1;"}};

   var topBar=RowX("height:50px;flex-shrink:0;padding:0 14px;display:flex;flex-direction:row;align-items:center;gap:10px;border-bottom:1px solid "+BorderColor+";background:"+SurfaceColor+";",
    Col("display:flex;flex-direction:column;gap:1px;min-width:220px;max-width:480px;",
     Lbl("前台行为图编辑器",true),
     Note(setName+"  /  "+behaviorName+(string.IsNullOrEmpty(behaviorKind)?"":"  ·  "+behaviorKind))),
    new Div{Style="flex:1;"},
    new Text((session?.Dirty??false)?"● 有未保存修改":""){Style="font-size:12px;color:#e8a33d;"},
    Btn("保存行为",SaveFromOuter,true,"BehaviorSaveButton"),
    Btn("撤销",()=>{session?.Document.Undo();revision.Value++;},false,"BehaviorUndoButton"),
    Btn("重做",()=>{session?.Document.Redo();revision.Value++;},false,"BehaviorRedoButton"),
    TourTarget(Btn("独立预览窗口",OpenNativeAnimationEditorEntry),"BehaviorOpenGraphCanvas"),
    TourTarget(Btn("帮助",()=>{helpDialogOpen.Value=true;revision.Value++;}),"BehaviorHelpButton"));

   Node workspace;
   if(session is not null)
   {
    FrontedResourceResolver resource=new(ResourceRoot);
    IFrontedBindingSource binding=new BehaviorEditor.StaticAnimationPreviewBinding();
    if(owner is not null)
    {
     var path=owner.packageDir.Peek();
     if(!string.IsNullOrWhiteSpace(path))resource=FrontedPackage.LoadDirectory(path).CreateResourceResolver(ResourceRoot);
     binding=new FrontBindings(owner,new DesignerPreviewState(AssetRoot));
    }
    Window targetWindow=WindowReference??throw new InvalidOperationException("行为图窗口尚未初始化。");
    var embeddedEditor=new NativeBehaviorAnimationEditor(session,layout,resource,binding,targetWindow,()=>SaveSessionNow(),sig=>owner?.OriginalTourSignal(sig),null,null,true,"BehaviorActionEditor",fn=>childSave=fn,()=>IsDark){Key="embedded-anim-"+sessionSet+"-"+sessionBehavior+"-"+sessionGeneration};
    workspace=Col("flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;",embeddedEditor);
   }
   else
   {
    workspace=new Div{Style="flex:1;min-width:0;min-height:0;display:flex;align-items:center;justify-content:center;",Children=[Note("请选择左侧控件或新增一个行为开始编辑。")]};
   }

   var children=new List<Node>
   {
    titleBar,topBar,
    new Div{Style="flex:1;min-height:0;display:flex;flex-direction:row;gap:10px;padding:10px 12px 12px;",Children=[LeftPanel(sets,set,behavior,s,bi),workspace]}
   };
   if(status.Peek().Length>0)children.Add(new Div{Style="flex-shrink:0;padding:0 16px 6px;",Children=[Note(status.Peek())]});
   if(switchPromptOpen.Value)
   {
    children.Add(NativePromptDialogs.Build(new NativePromptDialogs.Prompt{
     Title="切换前保存当前行为修改？",Content=DialogBody("当前行为有未保存的修改。保存后再切换，还是放弃这次修改？"),PrimaryText="保存并切换",SecondaryText="放弃",CloseText="取消",
     DefaultButton=F.ContentDialogButton.Primary,LightDismiss=false,PrimaryId="BehaviorSwitchSave",SecondaryId="BehaviorSwitchDiscard",CloseId="BehaviorSwitchCancel",
     ValidatePrimary=()=>SaveSessionTry(),
     OnPrimary=()=>{CommitSelect(pendingSet,pendingBehavior);},
     OnSecondary=()=>{CommitSelect(pendingSet,pendingBehavior);},
     OnClose=()=>{}
    },true,_=>{},()=>{switchPromptOpen.Value=false;revision.Value++;},()=>Root));
   }
   if(closePromptOpen.Value)
   {
    children.Add(NativePromptDialogs.Build(new NativePromptDialogs.Prompt{
     Title="关闭前台行为图",Content=DialogBody(string.IsNullOrEmpty(closeDialogError)?"当前行为有未保存的修改。关闭前要保存吗？":"无法保存："+closeDialogError+"\n请修正后重试，或放弃修改直接关闭。"),
     PrimaryText="保存并关闭",SecondaryText="放弃",CloseText="取消",DefaultButton=F.ContentDialogButton.Primary,LightDismiss=false,
     PrimaryId="BehaviorCloseSave",SecondaryId="BehaviorCloseDiscard",CloseId="BehaviorCloseCancel",
     ValidatePrimary=()=>SaveSessionTry(),
     OnPrimary=()=>{allowWindowClose=true;windowRef?.Close();},
     OnSecondary=()=>{allowWindowClose=true;windowRef?.Close();},
     OnClose=()=>{}
    },true,_=>{},()=>{closePromptOpen.Value=false;revision.Value++;},()=>Root));
   }
   if(triggerDialogOpen.Value)
   {
    children.Add(NativePromptDialogs.Build(new NativePromptDialogs.Prompt{
     Title="编辑触发器（"+triggerKind+"）",
     Content=Col("display:flex;flex-direction:column;gap:8px;",Note("常用格式：{\"EventType\":\"Guidance.StepChanged\"}；Loop 停止触发器为 JSON 数组。"),new FrontedInputField{TargetId="BehaviorTriggerJsonInput",Value=triggerDraftJson,InputStyle="height:36px;width:100%;font-size:12px;",Changed=t=>triggerDraftJson=t},string.IsNullOrEmpty(triggerDialogError)?new Fragment([]):new Text(triggerDialogError){Style="font-size:12px;color:#f1707a;"}),
     PrimaryText="应用",CloseText="取消",DefaultButton=F.ContentDialogButton.Primary,LightDismiss=true,Width=560,PrimaryId="BehaviorTriggerApply",CloseId="BehaviorTriggerCancel",
     ValidatePrimary=()=>{try{var parsed=JsonNode.Parse(triggerDraftJson);if(parsed is not (JsonObject or JsonArray)){triggerDialogError="触发器必须是 JSON 对象或数组。";return false;}ApplyTriggerEdit();return true;}catch(Exception ex){triggerDialogError="JSON 格式错误："+ex.Message;return false;}},
     OnPrimary=()=>{triggerDialogError="";revision.Value++;},
     OnClose=()=>{}
    },true,v=>triggerDialogOpen.Value=v,()=>{triggerDialogOpen.Value=false;triggerDialogError="";revision.Value++;},()=>Root));
   }
   if(helpDialogOpen.Value)
   {
    children.Add(NativePromptDialogs.Build(new NativePromptDialogs.Prompt{
     Title="行为图使用帮助",
     Content=DialogBody("1. 左侧选择控件与行为（当前行为类型显示在顶部副标题中）。\n2. 中央是原生节点图：自动对应行为的动画阶段（Transition 为退场 / 入场，Loop 为开始 / 循环 / 停止，其余为动画主图）。\n3. 左侧节点库点击即可添加节点；拖动右侧输出端口到左侧输入端口建立连线，点击连线可断开。\n4. 触控板操作：双指滑动平移画布；Ctrl + 双指滚动或双指捏合缩放画布。画布左下角也可直接调缩放比例。\n5. 选中“动画属性”等节点后，在右侧属性面板修改参数；底部可用合成比赛预览验证动画。\n6. 点击顶部“保存行为”会将触发器、行为列表与全部阶段节点原子保存并应用到前台窗口覆盖配置。"),
     PrimaryText="知道了",DefaultButton=F.ContentDialogButton.Primary,LightDismiss=true,Width=580,PrimaryId="BehaviorHelpOk",
     OnPrimary=()=>helpDialogOpen.Value=false
    },true,v=>helpDialogOpen.Value=v,()=>{helpDialogOpen.Value=false;revision.Value++;},()=>Root));
   }
   children.Add(owner?.BuildOriginalTourStep(Root)??new Fragment([]));
   return new Div{Style="width:100%;height:100%;min-height:0;display:flex;flex-direction:column;background:"+BgColor+";color:"+TextColor+";overflow:hidden;",Children=[..children]};
  }
 }
}
