using AwAUI;
using AwAUI.UI;
using AwAUI.Controls;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using System.Text.Json.Nodes;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{

 readonly Dictionary<string,string> editedFrontLayouts=new(StringComparer.Ordinal);
 static string OverrideScope(string key,string? packageId)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes((packageId??"builtin")+"|"+key)));
 static string OverrideIndex(string scope)=>Path.Combine(AppConstants.AppDataPath,"CustomFrontedLayouts","active",scope+".txt");
 string? ReadOverride(string key,string? packageId=null){
  var scope=OverrideScope(key,packageId);
  if(editedFrontLayouts.TryGetValue(scope,out var path)&&File.Exists(path))return path;
  var index=OverrideIndex(scope);if(!File.Exists(index))return null;
  try{path=File.ReadAllText(index).Trim();if(File.Exists(path)){_=FrontedLayout.Load(path);editedFrontLayouts[scope]=path;return path;}}catch(InvalidDataException){ }catch(IOException){ }
  return null;
 }
 void SetOverride(string key,string? packageId,string path){
  _=FrontedLayout.Load(path);var scope=OverrideScope(key,packageId);var index=OverrideIndex(scope);Directory.CreateDirectory(Path.GetDirectoryName(index)!);WriteOwnSettingsAtomic(index,path);editedFrontLayouts[scope]=path;
  InvalidateWebLayout();RefreshSavedFrontLayout(key);
 }
 void ValidateWritablePackageRoot(string path){
  var store=Path.GetFullPath(InstalledPackageStore).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
  string root=Path.GetFullPath(path);
  if(!root.StartsWith(store,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(root))throw new InvalidDataException("只能保存本程序中已安装的独立布局包。");
  for(string? current=root;current is not null&&current.StartsWith(store,StringComparison.OrdinalIgnoreCase);current=Path.GetDirectoryName(current))if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("布局包路径包含链接。");
 }
 void PointLegacyOverrideAtCanonical(string key,string? id,string canonical){
  var scope=OverrideScope(key,id);var index=OverrideIndex(scope);if(!File.Exists(index)&&!editedFrontLayouts.ContainsKey(scope))return;
  if(File.Exists(index)){var archive=Path.Combine(Path.GetDirectoryName(index)!,"history");Directory.CreateDirectory(archive);File.Copy(index,Path.Combine(archive,scope+"-"+Guid.NewGuid().ToString("N")+".txt"));WriteOwnSettingsAtomic(index,canonical);}
  editedFrontLayouts[scope]=canonical;
 }
 FrontedPackageWorkspace GetWritableWorkspace(string packageRootAtOpen,out bool created,out List<string> migratedScopes){
  migratedScopes=[];
  if(!string.Equals(packageRootAtOpen,packageDir.Value,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("当前活动布局包已切换，请重新打开要编辑的窗口。");
  created=string.IsNullOrEmpty(packageRootAtOpen);
  if(!created){ValidateWritablePackageRoot(packageRootAtOpen);return new(packageRootAtOpen);}
  var workspace=FrontedPackageWorkspace.CreateDefault(InstalledPackageStore,ResourceRoot,"本地自定义布局");
  // Migrate all legacy builtin overrides into the new editable package; preserve the old source files and indexes.
  foreach(var entry in workspace.Package.Windows){
   if(ReadOverride(entry.Window) is {} source){workspace.SaveWindowLayout(entry.Window,FrontedLayout.Load(source));migratedScopes.Add(OverrideScope(entry.Window,null));}
   var behaviorIndex=OverrideIndex(OverrideScope(entry.Window+".behaviors",null));
   if(File.Exists(behaviorIndex)){string behavior=File.ReadAllText(behaviorIndex).Trim();if(File.Exists(behavior)){workspace.SaveWindowBehavior(entry.Window,behavior);migratedScopes.Add(OverrideScope(entry.Window+".behaviors",null));}}
  }
  return workspace;
 }
 void FinishPackageSave(FrontedPackageWorkspace workspace,bool created,string key,IReadOnlyList<string> migratedScopes){
  if(created){
   Directory.CreateDirectory(AppConstants.AppDataPath);WriteOwnSettingsAtomic(Path.Combine(AppConstants.AppDataPath,"ActiveFrontPackage.txt"),workspace.Root);packageDir.Value=workspace.Root;
   // Only archive pointers successfully migrated into the new editable scheme. Source JSON remains unmodified.
   foreach(string scope in migratedScopes.Distinct(StringComparer.Ordinal)){
    string index=OverrideIndex(scope);if(File.Exists(index)){var history=Path.Combine(Path.GetDirectoryName(index)!,"history");Directory.CreateDirectory(history);File.Move(index,Path.Combine(history,scope+"-"+Guid.NewGuid().ToString("N")+".txt"));}
    editedFrontLayouts.Remove(scope);
   }
  }
  InvalidateWebLayout();
  if(created){foreach(var windowKey in frontWindows.Keys.ToArray())RefreshSavedFrontLayout(windowKey);}else RefreshSavedFrontLayout(key);
  Refresh();Report(created?"已创建并激活可编辑布局方案。":"已保存布局并刷新前台窗口。");
 }
 string CommitCurrentWindowOptions(string key,string packageRootAtOpen,FrontedLayout requested){
   if(OriginalTourActive){var old=OriginalTourLayout(key);var obj=JsonNode.Parse(old.Raw.GetRawText())!.AsObject();obj["WindowSettings"]=JsonNode.Parse(requested.WindowSettings.GetRawText());return CommitOriginalTourLayout(key,FrontedLayout.Parse(obj.ToJsonString(),old.IsBo3));}
  if(!string.Equals(packageRootAtOpen,packageDir.Value,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Active package changed.");
  var active=string.IsNullOrWhiteSpace(packageRootAtOpen)?null:FrontedPackage.LoadDirectory(packageRootAtOpen);var persisted=LoadEditedLayout(key,EffectivePackageForKey(key,active));var json=JsonNode.Parse(persisted.Raw.GetRawText())!.AsObject();
  json["WindowSettings"]=JsonNode.Parse(requested.WindowSettings.GetRawText());
  return CommitCurrentLayout(key,packageRootAtOpen,FrontedLayout.Parse(json.ToJsonString(),persisted.IsBo3));
 }
 string CommitCurrentLayout(string key,string packageRootAtOpen,FrontedLayout edited){
   if(OriginalTourActive)return CommitOriginalTourLayout(key,edited);
  var workspace=GetWritableWorkspace(packageRootAtOpen,out bool created,out var migratedScopes);
  bool builtin=WindowTypes.Any(w=>w.Key==key);
  var path=workspace.SaveWindowLayout(key,edited,builtin);
  PointLegacyOverrideAtCanonical(key,workspace.Package.PackageId,path);
  FinishPackageSave(workspace,created,key,migratedScopes);return path;
 }
 string CommitCurrentBehavior(string key,string packageRootAtOpen,string sourcePath){
  var workspace=GetWritableWorkspace(packageRootAtOpen,out bool created,out var migratedScopes);
  var path=workspace.SaveWindowBehavior(key,sourcePath);
  PointLegacyOverrideAtCanonical(key+".behaviors",workspace.Package.PackageId,path);
  FinishPackageSave(workspace,created,key,migratedScopes);return path;
 }
 string EditedLayoutPath(string key)=>ReadOverride(key)??LayoutFile(key);
 FrontedLayout LoadEditedLayout(string key,FrontedPackage? package=null)=>package is null?FrontedLayout.Load(EditedLayoutPath(key),isBo3.Value):ReadOverride(key,package.PackageId) is {} path?FrontedLayout.Load(path,isBo3.Value):package.OpenLayout(key,isBo3.Value);
 sealed class DesignerContentHost(MainView? owner=null) : Component
 {
  readonly State<int> revision=new(0);
  NativeFrontedEditor? current;bool forceClose;
  public void Set(NativeFrontedEditor editor){current=editor;revision.Value++;}
   public void DiscardTutorialWindow(){forceClose=true;HostWindow?.Close();}
  protected override void OnMount(){if(HostWindow is {} w){w.NonClientHitTest=HitTest;w.Closing+=CanClose;}if(owner is {} o&&Root is {} r)r.LayoutCompleted+=o.OriginalStepMeasure;}
  protected override void OnUnmount(){if(HostWindow is {} w){w.NonClientHitTest=null;w.Closing-=CanClose;}if(owner is {} o&&Root is {} r)r.LayoutCompleted-=o.OriginalStepMeasure;}
  bool CanClose(){if(forceClose||current is null||!current.HasPendingEdits)return true;current.RequestClose(()=>{forceClose=true;HostWindow?.Close();});return false;}
  WindowHitTestKind HitTest(Point point){if(HostWindow is not {} window||Root?.Host is not {} host)return WindowHitTestKind.Client;var size=host.Window.ClientSize;if(!window.IsMaximized){bool l=point.X<6,r=point.X>=size.Width-6,t=point.Y<6,b=point.Y>=size.Height-6;if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;}return point.Y<35&&point.X<size.Width-120?WindowHitTestKind.Caption:WindowHitTestKind.Client;}
  internal UIRoot? ProofRoot=>Root;

  protected override Node Build(){_=revision.Value;return new Div{Style="width:100%;height:100%;min-height:0;display:flex;flex-direction:column;",Children=current is {} editor?[editor,owner?.BuildOriginalTourStep(Root)??new Fragment([])]:[]};}
 }
 Window? nativeDesignerWindow;
 NativeFrontedEditor? nativeDesigner;
 string? nativeDesignerScope;
 void OpenNativeLayoutEditor(string key)
 {
  try{
   if(nativeDesignerWindow is {} existing&&nativeDesigner is {} current){existing.Show();current.RequestWindowSwitch(key,force:!string.Equals(nativeDesignerScope,packageDir.Value,StringComparison.Ordinal));return;}
   var window=new Window(new WindowOptions{Title="前台布局设计器",Size=new Size(1280,720),MinWidth=1100,MinHeight=700,Resizable=true,Decorations=WindowDecorations.ExtendClientArea,ShowActivated=!NeoApplication.CaptureTest,ShowInTaskbar=!NeoApplication.CaptureTest,StartupLocation=NeoApplication.CaptureTest?WindowStartupLocation.Manual:WindowStartupLocation.CenterScreen,Position=NeoApplication.CaptureTest?new Point(-3800,-2500):null});var host=new DesignerContentHost(this);window.Content=host;
   void LoadEditor(string nextKey){
    FrontedPackage? pkg=null;FrontedResourceResolver resources;
    if(!OriginalTourActive&&!string.IsNullOrWhiteSpace(packageDir.Value)){pkg=EffectivePackageForKey(nextKey,FrontedPackage.LoadDirectory(packageDir.Value));resources=pkg is null?new(ResourceRoot):pkg.CreateResourceResolver(ResourceRoot);}else resources=new(ResourceRoot);
    var layout=OriginalTourActive?OriginalTourLayout(nextKey):LoadEditedLayout(nextKey,pkg);string openedScope=packageDir.Value;
    var choices=ActiveWindows().Select(entry=>(entry.Key,Title:WindowTypes.Any(w=>w.Key==entry.Key)?AppLocale.Key("Designer.Window."+entry.Key,entry.Title):entry.Title)).ToArray();
    var editor=new NativeFrontedEditor(new FrontedDesignerDocument(layout),resources,new FrontBindings(this,new DesignerPreviewState(AssetRoot)),nextKey,path=>{
     if(!OriginalTourActive)SetOverride(nextKey,pkg?.PackageId,path);Report("已保存布局。");
    },(path,edited)=>{if(OriginalTourActive)throw new InvalidOperationException("教程不导出用户布局文件");FrontedPackageExport.SaveNew(path,nextKey,edited,pkg,EditedBehaviorPath(nextKey,pkg));},()=>OpenBehaviorEditor(nextKey,pkg),dark.Value,choices,LoadEditor,()=>dark.Value,edited=>{
     string actual=CommitCurrentLayout(nextKey,openedScope,edited);if(OriginalTourActive)return (actual,new FrontedResourceResolver(ResourceRoot));openedScope=packageDir.Value;nativeDesignerScope=openedScope;
     pkg=EffectivePackageForKey(nextKey,FrontedPackage.LoadDirectory(openedScope));var resolved=pkg is null?new FrontedResourceResolver(ResourceRoot):pkg.CreateResourceResolver(ResourceRoot);return (actual,resolved);
    },ReadOverride(nextKey,pkg?.PackageId)??(pkg is null?LayoutFile(nextKey):pkg.LayoutPath(nextKey)),WindowTypes.Any(w=>w.Key==nextKey)?()=>FrontedLayout.Load(LayoutFile(nextKey),false):null,edited=>{
     string actual=CommitCurrentWindowOptions(nextKey,openedScope,edited);if(OriginalTourActive)return (actual,new FrontedResourceResolver(ResourceRoot));openedScope=packageDir.Value;nativeDesignerScope=openedScope;
     pkg=EffectivePackageForKey(nextKey,FrontedPackage.LoadDirectory(openedScope));return (actual,pkg is null?new FrontedResourceResolver(ResourceRoot):pkg.CreateResourceResolver(ResourceRoot));
    },()=>OriginalTourActive){Key="native-designer-"+nextKey+"-"+Guid.NewGuid().ToString("N")};
    nativeDesignerScope=packageDir.Value;nativeDesigner=editor;window.Title="前台布局设计器 · "+layout.DisplayName();host.Set(editor);
   }
   LoadEditor(key);nativeDesignerWindow=window;window.Closed+=_=>{if(ReferenceEquals(nativeDesignerWindow,window)){nativeDesignerWindow=null;nativeDesigner=null;nativeDesignerScope=null;}};window.Show();OriginalTourSignal("DesignerV3.Opened");
  }catch(Exception e){Report("无法打开布局设计器："+e.Message);}
 }
 sealed partial class NativeFrontedEditor(FrontedDesignerDocument document,FrontedResourceResolver resources,IFrontedBindingSource bindings,string key,Action<string> saved,Action<string,FrontedLayout> export,Action openBehaviors,bool darkMode=true,IReadOnlyList<(string Key,string Title)>? windowChoices=null,Action<string>? switchWindow=null,Func<bool>? themeProvider=null,Func<FrontedLayout,(string Path,FrontedResourceResolver Resources)>? commitLayout=null,string? layoutSourcePath=null,Func<FrontedLayout>? builtInLayout=null,Func<FrontedLayout,(string Path,FrontedResourceResolver Resources)>? commitWindowOptions=null,Func<bool>? tutorialMode=null):Component
 {
  readonly State<int> update=new(0); readonly State<string> selection=new(""),status=new(""),query=new("");
  readonly State<string> savePath=new(Path.Combine(AppConstants.AppDataPath,"CustomFrontedLayouts",key+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]+".json"));
  string x="",y="",w="",h="",customProperty="",customValue="",newName="",background="";
  bool initialized;
  string? savedJson;
  readonly State<string?> pendingWindow=new((string?)null);
  public bool HasPendingEdits=>IsDirty;
  Action? approveClose;readonly State<bool> pendingClose=new(false);
  public void RequestClose(Action close){approveClose=close;pendingClose.Value=true;}
  bool IsDirty=>savedJson is not null&&!string.Equals(savedJson,document.Layout.Raw.GetRawText(),StringComparison.Ordinal);
  public void RequestWindowSwitch(string target,bool force=false){if(switchWindow is null||(!force&&target==key))return;if(IsDirty){pendingWindow.Value=target;return;}TrySwitchWindow(target);}
  Node CloseConfirmation()
  {
   var done=approveClose;
   var spec=new NativePromptDialogs.Prompt{Title="尚未保存布局",Content=PromptBody("关闭设计器前是否保存当前修改？"),PrimaryText="保存并关闭",SecondaryText="放弃修改",CloseText="取消",
    PrimaryId="DesignerCloseSave",SecondaryId="DesignerCloseDiscard",CloseId="DesignerCloseCancel",
    ValidatePrimary=()=>{try{Save();return true;}catch(Exception e){status.Value=e.Message;update.Value++;return false;}},
    OnPrimary=()=>done?.Invoke(),OnSecondary=()=>done?.Invoke()};
   return NativePromptDialogs.Build(spec,pendingClose.Value,open=>{if(!open&&!spec.Handled){pendingClose.Value=false;approveClose=null;}},()=>{pendingClose.Value=false;approveClose=null;},()=>Root);
  }
  Node PromptBody(string text){var list=new List<Node>{new Text(text){Style="font-size:14px;white-space:pre-wrap;"}};if(status.Value.Length>0)list.Add(new Text(status.Value){Style="font-size:12px;color:#d13438;white-space:pre-wrap;margin-top:8px;"});return new Div{Style="display:flex;flex-direction:column;gap:4px;",Children=[..list]};}
  void TrySwitchWindow(string target){try{pendingWindow.Value=null;switchWindow?.Invoke(target);}catch(Exception e){status.Value=e.Message;update.Value++;}}
  Node WindowSelector(){var choices=windowChoices??new[]{(Key:key,Title:document.Layout.DisplayName())};int selected=Math.Max(0,Array.FindIndex(choices.ToArray(),item=>item.Key==key));var combo=new AwA.FluentUI.ComboBox(choices.Select(c=>c.Title).ToArray()){Id="DesignerWindowSelector",SelectedIndex=selected,Style="width:200px;"};combo.SelectedIndexChanged=i=>{combo.SelectedIndex=selected;if(i>=0&&i<choices.Count&&i!=selected)RequestWindowSwitch(choices[i].Key);};return combo;}
  Node SwitchConfirmation(string target)
  {
   var spec=new NativePromptDialogs.Prompt{Title="尚未保存布局",Content=PromptBody("切换窗口前是否保存当前修改？"),PrimaryText="保存并切换",SecondaryText="放弃修改",CloseText="取消",
    PrimaryId="DesignerSwitchSave",SecondaryId="DesignerSwitchDiscard",CloseId="DesignerSwitchCancel",
    ValidatePrimary=()=>{try{Save();return true;}catch(Exception e){status.Value=e.Message;update.Value++;return false;}},
    OnPrimary=()=>TrySwitchWindow(target),OnSecondary=()=>TrySwitchWindow(target)};
   return NativePromptDialogs.Build(spec,pendingWindow.Value!=null,open=>{if(!open&&!spec.Handled)pendingWindow.Value=null;},()=>pendingWindow.Value=null,()=>Root);
  }
  string windowWidth="",windowHeight="",windowLeft="",windowTop="",windowColor="",canvasWidth="",canvasHeight="";
  readonly State<int> windowStretch=new(1);
  readonly State<bool> windowTransparent=new(true),windowTopmost=new(false),showWindowOptions=new(false);
  static readonly string[] StretchModes=["None","Fill","Uniform","UniformToFill"];
  void SyncWindowOptions(){var l=document.Layout;string N(double? n)=>n?.ToString(CultureInfo.InvariantCulture)??"";windowWidth=N(l.WindowWidth);windowHeight=N(l.WindowHeight);windowLeft=N(l.WindowSettings.OptNum("WindowLeft"));windowTop=N(l.WindowSettings.OptNum("WindowTop"));windowColor=l.WindowSettings.Str("BackgroundColor")??"#00000000";canvasWidth=N(l.CanvasWidth);canvasHeight=N(l.CanvasHeight);windowTransparent.Value=l.AllowsTransparency;windowTopmost.Value=l.Topmost;windowStretch.Value=Math.Max(0,Array.IndexOf(StretchModes,l.WindowSettings.Str("ViewboxStretch")??"Fill"));}
  double? OptionalNumber(string value)=>string.IsNullOrWhiteSpace(value)?null:Number(value);
  void ApplyWindowOptions(){
   try{
    void Apply(FrontedDesignerDocument target)=>target.SetWindowOptions(Number(windowWidth),Number(windowHeight),OptionalNumber(windowLeft),OptionalNumber(windowTop),windowTransparent.Value,windowTopmost.Value,windowColor,StretchModes[windowStretch.Value]);
    if(commitWindowOptions is null){Apply(document);SyncWindowOptions();status.Value="已更改";update.Value++;return;}
    var draft=new FrontedDesignerDocument(document.Layout);Apply(draft);
    var committed=commitWindowOptions(draft.Layout);
    document.AcceptCommittedWindowSettings(draft.Layout.WindowSettings);
    if(savedJson is not null){var baseline=JsonNode.Parse(savedJson)!.AsObject();baseline["WindowSettings"]=JsonNode.Parse(draft.Layout.WindowSettings.GetRawText());savedJson=baseline.ToJsonString();}
    resources=committed.Resources;lastSavedPath=committed.Path;SyncWindowOptions();status.Value="已应用并保存窗口设置，其他布局草稿仍未保存";update.Value++;
   }catch(Exception e){SyncWindowOptions();status.Value=e.Message;update.Value++;}
  }
  void ApplyCanvasSize()=>Attempt(()=>{document.SetCanvasSize(Number(canvasWidth),Number(canvasHeight));SyncWindowOptions();ResetFit();});
  Node WindowOptionsEditor()=>new Div{Id="ShowWindowProperties",Children=[new AwA.FluentUI.Expander{Header="窗口选项",DefaultIsExpanded=false,Content=Column(
   Row(FieldBox("窗口宽度",windowWidth,v=>windowWidth=v,"116px","WindowWidthInput"),FieldBox("窗口高度",windowHeight,v=>windowHeight=v,"116px")),
   Row(FieldBox("窗口 X（空＝居中）",windowLeft,v=>windowLeft=v,"116px"),FieldBox("窗口 Y（空＝居中）",windowTop,v=>windowTop=v,"116px")),
   new AwA.FluentUI.ToggleSwitch{Id="DesignerWindowTransparency",IsOn=windowTransparent.Value,IsOnChanged=v=>{windowTransparent.Value=v;if(commitWindowOptions is not null)ApplyWindowOptions();},OnContent="允许透明",OffContent="不透明"},
   new AwA.FluentUI.ToggleSwitch{IsOn=windowTopmost.Value,IsOnChanged=v=>windowTopmost.Value=v,OnContent="置顶",OffContent="不置顶"},
   FieldBox("背景色 #AARRGGBB",windowColor,v=>windowColor=v),
   new AwA.FluentUI.ComboBox(StretchModes){SelectedIndex=windowStretch.Value,SelectedIndexChanged=i=>{if(i>=0&&i<StretchModes.Length)windowStretch.Value=i;}},
   new AwA.FluentUI.Button("应用窗口设置",_=>ApplyWindowOptions()){Id="ApplyWindowOptions"})}]};
  Node CanvasOptionsEditor()=>new Div{Id="CanvasOptionsExpander",Children=[new AwA.FluentUI.Expander{Header="画布设置",DefaultIsExpanded=false,Content=Column(
   Row(FieldBox("画布宽度",canvasWidth,v=>canvasWidth=v,"116px"),FieldBox("画布高度",canvasHeight,v=>canvasHeight=v,"116px")),
   new AwA.FluentUI.Button("应用画布尺寸",_=>ApplyCanvasSize()){Id="ApplyCanvasSize"},
   FieldBox("网格间距",gridText.Value,v=>gridText.Value=v),
   Button(document.IsBo3?"切换默认 / BO5":"切换 BO3",()=>Attempt(()=>{document.IsBo3=!document.IsBo3;Select(selection.Value);})),
   Button("创建 BO3 独立布局",()=>Attempt(()=>document.EnableBo3(true))))}]};
  protected override void OnMount(){if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);if(Root is {} root){ApplyEditorTheme(IsEditorDark);root.LayoutCompleted+=MeasureDesignerViewport;}}
  protected override void OnUnmount(){if(Root is {} root)root.LayoutCompleted-=MeasureDesignerViewport;}
  static Node Label(string text)=>new Text(text){Style="font-size:12px;"};
  bool IsEditorDark=>themeProvider?.Invoke()??darkMode;
  bool? lastEditorTheme;
  void ApplyEditorTheme(bool isDark){if(Root is not {} root||lastEditorTheme==isDark)return;lastEditorTheme=isDark;global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(root,isDark?global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark:global::AwAUI.Themes.Fluent.FluentThemeVariant.Light);}
  string EditorSurface=>IsEditorDark?"#292929":"#f9f9f9";
  string EditorText=>IsEditorDark?"#f2f2f2":"#161616";
  string EditorCard=>IsEditorDark?"#3b3b3b":"#eeeeee";
  static Node Button(string text,Action click)=>new AwA.FluentUI.Button(text,_=>click());
  static Node FieldBox(string label,string value,Action<string> changed,string width="100%",string? id=null){var box=new FrontedInputField{TargetId=id,Value=value,InputStyle="height:29px;width:"+width+";font-size:12px;",Changed=changed};return new Div{Style="flex-direction:column;gap:3px;",Children=[Label(label),box]};}
  static Div Column(params Node[] children)=>new(){Style="display:flex;flex-direction:column;gap:7px;",Children=[..children]};
  static Div Row(params Node[] children)=>new(){Style="display:flex;flex-direction:row;gap:6px;align-items:center;flex-wrap:wrap;",Children=[..children]};
  void Attempt(Action a){try{a();status.Value="已更新";update.Value++;}catch(Exception e){status.Value=e.Message;}}
  void Select(string name)=>SetSelection(name,false);
  double Number(string value){if(!value.TrimStart().StartsWith("="))return double.Parse(value,CultureInfo.InvariantCulture);var current=document.Layout.Controls.FirstOrDefault(c=>c.Name==selection.Value);var l=document.Layout;if(!FrontedNumericExpressionEvaluator.TryEvaluate(value,key=>key.ToLowerInvariant() switch{"x" or "left"=>(true,current?.X??0),"y" or "top"=>(true,current?.Y??0),"width"=>(true,current?.Width??40),"height"=>(true,current?.Height??24),"canvas.width"=>(true,l.CanvasWidth),"canvas.height"=>(true,l.CanvasHeight),_=>(false,0)},out var result,out var error))throw new InvalidDataException(error);return result;}
  void Save(){
   if(commitLayout is not null){
    if(!IsDirty)return;
    var committed=commitLayout(document.Layout);resources=committed.Resources;lastSavedPath=committed.Path;savedJson=document.Layout.Raw.GetRawText();status.Value="已保存布局："+committed.Path;update.Value++;return;
   }
   var p=Path.GetFullPath(savePath.Value);if(!string.Equals(Path.GetExtension(p),".json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请使用 .json 文件。");
   Directory.CreateDirectory(Path.GetDirectoryName(p)!);document.SaveNew(p);saved(p);savedJson=document.Layout.Raw.GetRawText();status.Value="已保存新文件："+p;
   // Subsequent edits get a new filename; never overwrite upstream/another edited file.
   savePath.Value=Path.Combine(Path.GetDirectoryName(p)!,Path.GetFileNameWithoutExtension(p)+"-next.json");
  }

  protected override Node Build(){
   _=update.Value;_=selectionTick.Value;var mode=IsEditorDark;if(lastEditorTheme!=mode)Root?.RequestAfterLayout(()=>ApplyEditorTheme(mode));var layout=document.Layout;var pending=pendingWindow.Value;bool closing=pendingClose.Value;
   if(!initialized){initialized=true;savedJson=layout.Raw.GetRawText();SyncWindowOptions();selection.Value="";background=layout.BackgroundImage??"";}
   var c=layout.Controls.FirstOrDefault(c=>c.Name==selection.Value);
   var controls=layout.Controls.Where(c=>string.IsNullOrWhiteSpace(query.Value)||c.Name.Contains(query.Value,StringComparison.OrdinalIgnoreCase)||c.Type.Contains(query.Value,StringComparison.OrdinalIgnoreCase)).GroupBy(c=>c.ZIndex).OrderByDescending(g=>g.Key).Select(group=>(Node)new Div{Style="padding:6px;background:"+EditorCard+";border-radius:4px;display:flex;flex-direction:column;gap:3px;",Children=[
    Row(new Text($"层级 {group.Key}"){Style="font-weight:600;font-size:13px;flex:1;"},Label($"{group.Count()} 个控件")),
    ..group.Select(c=>(Node)new Div{Key=c.Name,Style="padding:7px;border-radius:4px;background:"+(selectedNames.Contains(c.Name)?(IsEditorDark?"#244c65":"#cfe5ff"):(IsEditorDark?"#464646":"#fafafa"))+";cursor:pointer;flex-direction:column;gap:3px;",OnPointerDown=e=>{SetSelection(c.Name,e.Modifiers.HasFlag(KeyModifiers.Control));e.StopPropagation();},Children=[new Text(c.Name){Style="font-weight:600;font-size:14px;"},Row(new Text(c.Type){Style="font-size:12px;flex:1;"},Label("Z "+c.ZIndex))]})
   ]});
   var left=TourTarget(new Div{Style="display:flex;flex-direction:column;gap:7px;flex:1;min-height:0;overflow:hidden;",Children=[new Text("控件列表"){Style="font-size:18px;font-weight:600;"},FieldBox("按名称或类型筛选",query.Value,s=>query.Value=s),new Div{Style="flex:1;min-height:0;overflow:auto;display:flex;flex-direction:column;gap:7px;scrollbar-width:thin;scrollbar-color:#777 transparent;",Children=[..controls],Id="LayerPanelScrollViewer"}]},"LayerPanelHostGrid");
   var scale=EffectiveScale(layout);var paneW=layout.CanvasWidth*scale;var paneH=layout.CanvasHeight*scale;
   var preview=new FrontedCanvas{Key="preview-"+update.Value+"-"+scale,Layout=layout,Resources=resources,Bindings=bindings,InitialWidth=paneW,InitialHeight=paneH,TrackWindowSize=false,DesignerPreviewRefs=previewRefs};
   var items=new List<Node>{Label("属性编辑"),Label(c?.Name??"未选择控件"),Row(FieldBox("X",x,s=>x=s,"90px","FirstEditablePropertyEditor"),FieldBox("Y",y,s=>y=s,"90px")),Row(FieldBox("宽度",w,s=>w=s,"90px"),FieldBox("高度",h,s=>h=s,"90px")),
    Row(TourTarget(Button("应用位置 / 尺寸",()=>Attempt(()=>document.Move(selection.Value,Number(x),Number(y),string.IsNullOrWhiteSpace(w)?null:Number(w),string.IsNullOrWhiteSpace(h)?null:Number(h)))),"PropertyApplyButton"),Button("切换可见性",()=>Attempt(()=>document.Set(selection.Value,"Visibility",JsonValue.Create(c?.Visible==true?"Collapsed":"Visible"))))),
    FieldBox("新控件名称",newName,s=>newName=s),Row(Button("复制",()=>Attempt(()=>{document.Duplicate(selection.Value,newName);Select(newName);})),Button("新建文本",()=>Attempt(()=>{document.Add(newName,new JsonObject{["ControlType"]="Text",["Text"]="新文本",["Left"]=0,["Top"]=0,["Width"]=180,["Height"]=40,["ZIndex"]=99,["Color"]="#FFFFFFFF",["FontSize"]=22});Select(newName);})),Button("移除",()=>Attempt(()=>{document.Remove(selection.Value);Select(document.Layout.Controls.FirstOrDefault()?.Name??"");}))),
    Label("高级属性（JSON 值，保留原格式）"),FieldBox("属性名",customProperty,s=>customProperty=s),FieldBox("值，如 \"Center\" 或 24",customValue,s=>customValue=s),Button("写入属性",()=>Attempt(()=>document.Set(selection.Value,customProperty,JsonNode.Parse(customValue)))),
    FieldBox("背景资源 URI",background,s=>background=s),Button("应用背景",()=>Attempt(()=>{if(!string.IsNullOrWhiteSpace(background)&&resources.Resolve(background)==null)throw new InvalidDataException("资源不存在或路径不安全。请填写原版 Resources/… 或当前包 bpui://… URI");document.SetBackground(string.IsNullOrWhiteSpace(background)?null:background);})),
    FieldBox("导出路径（.bpui）",savePath.Value,s=>savePath.Value=s),Button("保存布局",()=>{try{Save();}catch(Exception e){status.Value=e.Message;}}),Button("导出 .bpui",()=>Attempt(()=>{if(tutorialMode?.Invoke()==true)throw new InvalidOperationException("教程不导出真实布局包");var p=Path.ChangeExtension(savePath.Value,".bpui");Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(p))!);export(p,document.Layout);status.Value="已导出："+p;}))};
   if(c!=null)items.Insert(2,BindingTools(c));
   var center=BuildAdvancedSurface(layout,preview,paneW,paneH,scale,c);
   var selectedPanel=c is null?new Div{Style="display:flex;flex-direction:column;flex:1;min-height:0;",Children=[new Text("选中控件"){Style="font-size:18px;font-weight:600;"},Label("未选中控件"),new Div{Style="height:24px;"},Label("校验消息："+ValidateEditor().Length),new Text("属性"){Style="font-size:16px;font-weight:600;"},new Div{Style="flex:1;min-height:0;align-items:center;justify-content:center;",Children=[Label("未选中控件")]}]}:new Div{Style="flex:1;min-height:0;overflow:auto;display:flex;flex-direction:column;",Children=[Column(items.ToArray())]};
   return new Div{Style="gap:0;background:"+(IsEditorDark?"#202020":"#f3f3f3")+";color:"+EditorText+";display:flex;flex-direction:column;width:100%;height:100%;min-width:0;min-height:0;overflow:hidden;",OnKeyDown=EditorKey,Children=[
    EditorTitleBar(),EditorToolbar(),
    new Div{Style="display:flex;flex-direction:row;gap:5px;min-height:0;flex:1;",Children=[
     new Div{Style="width:280px;flex-shrink:0;min-height:0;display:flex;flex-direction:column;padding:12px 0 12px 12px;",Children=[new Div{Style="background:"+EditorSurface+";border-radius:4px;flex:1;min-height:0;display:flex;flex-direction:column;padding:12px;",Children=[left]}]},
     new Div{Style="flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;padding:12px 0;",Children=[center]},
     new Div{Style="width:380px;flex-shrink:0;min-height:0;display:flex;flex-direction:column;padding:12px 12px 12px 0;",Children=[new Div{Id="PropertyPanelHost",Style="background:"+EditorSurface+";border-radius:4px;flex:1;min-height:0;padding:12px;gap:8px;overflow:auto;scrollbar-width:thin;scrollbar-color:#777 transparent;display:flex;flex-direction:column;",Children=[selectedPanel,CanvasOptionsEditor(),WindowOptionsEditor()]}]}
    ]},EditorFooter(layout,scale),..(pending is {} next?new Node[]{SwitchConfirmation(next)}:Array.Empty<Node>()),..(closing?new Node[]{CloseConfirmation()}:Array.Empty<Node>()),..(editorNotice.Value is {} notice?new Node[]{NoticeDialog(notice)}:Array.Empty<Node>())]};
  }
 }
}

