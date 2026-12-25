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
  var scope=OverrideScope(key,packageId);editedFrontLayouts[scope]=path;
  var index=OverrideIndex(scope);Directory.CreateDirectory(Path.GetDirectoryName(index)!);File.WriteAllText(index,path);
 }
 string EditedLayoutPath(string key)=>ReadOverride(key)??LayoutFile(key);
 FrontedLayout LoadEditedLayout(string key,FrontedPackage? package=null)=>package is null?FrontedLayout.Load(EditedLayoutPath(key),isBo3.Value):ReadOverride(key,package.PackageId) is {} path?FrontedLayout.Load(path,isBo3.Value):package.OpenLayout(key,isBo3.Value);
 void OpenNativeLayoutEditor(string key)
 {
  try{
   FrontedPackage? pkg=null;FrontedResourceResolver resources;
   if(!string.IsNullOrWhiteSpace(packageDir.Value)){
    pkg=EffectivePackageForKey(key,FrontedPackage.LoadDirectory(packageDir.Value));resources=pkg is null?new(ResourceRoot):pkg.CreateResourceResolver(ResourceRoot);
   }else resources=new(ResourceRoot);
   var layout=LoadEditedLayout(key,pkg);
   var window=new Window(new WindowOptions{Title="前台布局设计器 — "+layout.DisplayName(),Size=new Size(1280,720),MinWidth=1100,MinHeight=700,Resizable=true});
   window.Content=new NativeFrontedEditor(new FrontedDesignerDocument(layout),resources,Bindings,key,path=>{
    SetOverride(key,pkg?.PackageId,path);InvalidateWebLayout();Report("已保存自定义布局："+path+"；重新打开前台窗口应用。");
   },(path,edited)=>FrontedPackageExport.SaveNew(path,key,edited,pkg,EditedBehaviorPath(key,pkg)),()=>OpenBehaviorEditor(key,pkg));window.Show();
  }catch(Exception e){Report("设计器启动失败："+e.Message);}
 }
 sealed partial class NativeFrontedEditor(FrontedDesignerDocument document,FrontedResourceResolver resources,IFrontedBindingSource bindings,string key,Action<string> saved,Action<string,FrontedLayout> export,Action openBehaviors):Component
 {
  readonly State<int> update=new(0); readonly State<string> selection=new(""),status=new(""),query=new("");
  readonly State<string> savePath=new(Path.Combine(AppConstants.AppDataPath,"CustomFrontedLayouts",key+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json"));
  string x="",y="",w="",h="",customProperty="",customValue="",newName="",background="";
  bool initialized;
  string windowWidth="",windowHeight="",windowLeft="",windowTop="",windowColor="",canvasWidth="",canvasHeight="";
  readonly State<int> windowStretch=new(1);
  readonly State<bool> windowTransparent=new(true),windowTopmost=new(false),showWindowOptions=new(false);
  static readonly string[] StretchModes=["None","Fill","Uniform","UniformToFill"];
  void SyncWindowOptions(){var l=document.Layout;string N(double? n)=>n?.ToString(CultureInfo.InvariantCulture)??"";windowWidth=N(l.WindowWidth);windowHeight=N(l.WindowHeight);windowLeft=N(l.WindowSettings.OptNum("WindowLeft"));windowTop=N(l.WindowSettings.OptNum("WindowTop"));windowColor=l.WindowSettings.Str("BackgroundColor")??"#00000000";canvasWidth=N(l.CanvasWidth);canvasHeight=N(l.CanvasHeight);windowTransparent.Value=l.AllowsTransparency;windowTopmost.Value=l.Topmost;windowStretch.Value=Math.Max(0,Array.IndexOf(StretchModes,l.WindowSettings.Str("ViewboxStretch")??"Fill"));}
  double? OptionalNumber(string value)=>string.IsNullOrWhiteSpace(value)?null:Number(value);
  void ApplyWindowOptions()=>Attempt(()=>{document.SetWindowOptions(Number(windowWidth),Number(windowHeight),OptionalNumber(windowLeft),OptionalNumber(windowTop),windowTransparent.Value,windowTopmost.Value,windowColor,StretchModes[windowStretch.Value]);SyncWindowOptions();});
  void ApplyCanvasSize()=>Attempt(()=>{document.SetCanvasSize(Number(canvasWidth),Number(canvasHeight));SyncWindowOptions();ResetFit();});
  Node WindowOptionsEditor()=>new AwA.FluentUI.Expander{Header="窗口和画布设置",DefaultIsExpanded=true,Content=Column(
   Row(FieldBox("窗口宽度",windowWidth,v=>windowWidth=v,"96px","WindowWidthInput"),FieldBox("窗口高度",windowHeight,v=>windowHeight=v,"96px")),
   Row(FieldBox("窗口 X（空＝居中）",windowLeft,v=>windowLeft=v,"96px"),FieldBox("窗口 Y（空＝居中）",windowTop,v=>windowTop=v,"96px")),
   new AwA.FluentUI.ToggleSwitch{IsOn=windowTransparent.Value,IsOnChanged=v=>windowTransparent.Value=v,OnContent="允许透明",OffContent="不透明"},
   new AwA.FluentUI.ToggleSwitch{IsOn=windowTopmost.Value,IsOnChanged=v=>windowTopmost.Value=v,OnContent="置顶",OffContent="不置顶"},
   FieldBox("背景色 #AARRGGBB",windowColor,v=>windowColor=v),
   new AwA.FluentUI.ComboBox(StretchModes){SelectedIndex=windowStretch.Value,SelectedIndexChanged=i=>{if(i>=0&&i<StretchModes.Length)windowStretch.Value=i;}},
   new AwA.FluentUI.Button("应用窗口设置",_=>ApplyWindowOptions()){Id="ApplyWindowOptions"},
   Row(FieldBox("画布宽度",canvasWidth,v=>canvasWidth=v,"96px"),FieldBox("画布高度",canvasHeight,v=>canvasHeight=v,"96px")),
   new AwA.FluentUI.Button("应用画布尺寸",_=>ApplyCanvasSize()){Id="ApplyCanvasSize"})};
  protected override void OnMount(){if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);if(Root is {} root)root.LayoutCompleted+=MeasureDesignerViewport;}
  protected override void OnUnmount(){if(Root is {} root)root.LayoutCompleted-=MeasureDesignerViewport;}
  static Node Label(string text)=>new Text(text){Style="font-size:12px;color:#555;"};
  static Node Button(string text,Action click)=>new AwA.FluentUI.Button(text,_=>click());
  static Node FieldBox(string label,string value,Action<string> changed,string width="100%",string? id=null){var box=new FrontedInputField{TargetId=id,Value=value,InputStyle="height:29px;width:"+width+";font-size:12px;",Changed=changed};return new Div{Style="flex-direction:column;gap:3px;",Children=[Label(label),box]};}
  static Div Column(params Node[] children)=>new(){Style="display:flex;flex-direction:column;gap:7px;",Children=[..children]};
  static Div Row(params Node[] children)=>new(){Style="display:flex;flex-direction:row;gap:6px;align-items:center;flex-wrap:wrap;",Children=[..children]};
  void Attempt(Action a){try{a();status.Value="已更新";update.Value++;}catch(Exception e){status.Value=e.Message;}}
  void Select(string name)=>SetSelection(name,false);
  double Number(string value){if(!value.TrimStart().StartsWith("="))return double.Parse(value,CultureInfo.InvariantCulture);var current=document.Layout.Controls.FirstOrDefault(c=>c.Name==selection.Value);var l=document.Layout;if(!FrontedNumericExpressionEvaluator.TryEvaluate(value,key=>key.ToLowerInvariant() switch{"x" or "left"=>(true,current?.X??0),"y" or "top"=>(true,current?.Y??0),"width"=>(true,current?.Width??40),"height"=>(true,current?.Height??24),"canvas.width"=>(true,l.CanvasWidth),"canvas.height"=>(true,l.CanvasHeight),_=>(false,0)},out var result,out var error))throw new InvalidDataException(error);return result;}
  void Save(){
   var p=Path.GetFullPath(savePath.Value);if(!string.Equals(Path.GetExtension(p),".json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请使用 .json 文件。");
   Directory.CreateDirectory(Path.GetDirectoryName(p)!);document.SaveNew(p);saved(p);status.Value="已保存新文件："+p;
   // Subsequent edits get a new filename; never overwrite upstream/another edited file.
   savePath.Value=Path.Combine(Path.GetDirectoryName(p)!,Path.GetFileNameWithoutExtension(p)+"-next.json");
  }

  protected override Node Build(){
   _=update.Value;_=selectionTick.Value;var layout=document.Layout;
   if(!initialized){initialized=true;SyncWindowOptions();selection.Value=layout.Controls.FirstOrDefault()?.Name??"";if(selection.Value.Length>0)selectedNames.Add(selection.Value);var first=layout.Controls.FirstOrDefault();if(first!=null){x=first.X.ToString(CultureInfo.InvariantCulture);y=first.Y.ToString(CultureInfo.InvariantCulture);w=first.Width?.ToString(CultureInfo.InvariantCulture)??"";h=first.Height?.ToString(CultureInfo.InvariantCulture)??"";newName=first.Name+"_Copy";}background=layout.BackgroundImage??"";}
   var c=layout.Controls.FirstOrDefault(c=>c.Name==selection.Value);
   var controls=layout.Controls.Where(c=>string.IsNullOrWhiteSpace(query.Value)||c.Name.Contains(query.Value,StringComparison.OrdinalIgnoreCase)||c.Type.Contains(query.Value,StringComparison.OrdinalIgnoreCase)).Select(c=>new Div{Style="padding:6px;border-radius:4px;background:"+(selectedNames.Contains(c.Name)?"#cfe5ff":"#f5f6f7")+";cursor:pointer;",OnPointerDown=e=>{SetSelection(c.Name,e.Modifiers.HasFlag(KeyModifiers.Control));e.StopPropagation();},Children=[Label(c.Name+" · "+c.Type)]});
   var left=TourTarget(Column(Label("控件树"),FieldBox("搜索",query.Value,s=>query.Value=s),new Div{Style="flex:1;min-height:0;overflow:auto;display:flex;flex-direction:column;gap:2px;",Children=[..controls],Id="LayerPanelScrollViewer"}),"LayerPanelHostGrid");
   var scale=EffectiveScale(layout);var paneW=layout.CanvasWidth*scale;var paneH=layout.CanvasHeight*scale;
   var preview=new FrontedCanvas{Key="preview-"+update.Value+"-"+scale,Layout=layout,Resources=resources,Bindings=bindings,InitialWidth=paneW,InitialHeight=paneH,TrackWindowSize=false,DesignerPreviewRefs=previewRefs};
   var items=new List<Node>{Label("属性编辑"),Label(c?.Name??"未选择控件"),Row(FieldBox("X",x,s=>x=s,"90px"),FieldBox("Y",y,s=>y=s,"90px")),Row(FieldBox("宽度",w,s=>w=s,"90px"),FieldBox("高度",h,s=>h=s,"90px")),
    Row(Button("应用位置 / 尺寸",()=>Attempt(()=>document.Move(selection.Value,Number(x),Number(y),string.IsNullOrWhiteSpace(w)?null:Number(w),string.IsNullOrWhiteSpace(h)?null:Number(h)))),Button("切换可见性",()=>Attempt(()=>document.Set(selection.Value,"Visibility",JsonValue.Create(c?.Visible==true?"Collapsed":"Visible"))))),
    FieldBox("新控件名称",newName,s=>newName=s),Row(Button("复制",()=>Attempt(()=>{document.Duplicate(selection.Value,newName);Select(newName);})),Button("新建文本",()=>Attempt(()=>{document.Add(newName,new JsonObject{["ControlType"]="Text",["Text"]="新文本",["Left"]=0,["Top"]=0,["Width"]=180,["Height"]=40,["ZIndex"]=99,["Color"]="#FFFFFFFF",["FontSize"]=22});Select(newName);})),Button("移除",()=>Attempt(()=>{document.Remove(selection.Value);Select(document.Layout.Controls.FirstOrDefault()?.Name??"");}))),
    Label("高级属性（JSON 值，保留原格式）"),FieldBox("属性名",customProperty,s=>customProperty=s),FieldBox("值，如 \"Center\" 或 24",customValue,s=>customValue=s),Button("写入属性",()=>Attempt(()=>document.Set(selection.Value,customProperty,JsonNode.Parse(customValue)))),
    FieldBox("背景资源 URI",background,s=>background=s),Button("应用背景",()=>Attempt(()=>{if(!string.IsNullOrWhiteSpace(background)&&resources.Resolve(background)==null)throw new InvalidDataException("资源不存在或路径不安全。请填写原版 Resources/… 或当前包 bpui://… URI");document.SetBackground(string.IsNullOrWhiteSpace(background)?null:background);})),
    FieldBox("保存路径（新文件）",savePath.Value,s=>savePath.Value=s),Button("另存布局",()=>Attempt(Save)),Button("导出 .bpui",()=>Attempt(()=>{var p=Path.ChangeExtension(savePath.Value,".bpui");Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(p))!);export(p,document.Layout);status.Value="已导出："+p;}))};
   if(c!=null)items.Insert(2,BindingTools(c));
   var center=BuildAdvancedSurface(layout,preview,paneW,paneH,scale,c);
   return new Div{Style="padding:14px;gap:9px;background:#edf1f5;display:flex;flex-direction:column;width:100%;height:100%;",Children=[
    Row(new Text("前台布局设计器"){Style="font-size:20px;color:#161d27;font-weight:600;"},Button("撤销",()=>Attempt(()=>{document.Undo();SyncWindowOptions();Select(selection.Value);})),Button("重做",()=>Attempt(()=>{document.Redo();SyncWindowOptions();Select(selection.Value);})),Button(document.IsBo3?"BO3":"默认 / BO5",()=>Attempt(()=>{document.IsBo3=!document.IsBo3;Select(selection.Value);})),Button("创建 BO3 独立布局",()=>Attempt(()=>document.EnableBo3(true))),TourTarget(Button("行为图",openBehaviors),"BehaviorPanelHost"),TourTarget(Button("另存布局",()=>Attempt(Save)),"SaveLayoutButton"),TourTarget(Button("Help",()=>status.Value="Select controls and drag the preview, edit properties, save a new layout."),"DesignerHelpButton")),
    new Div{Style="display:flex;flex-direction:row;gap:10px;min-height:0;flex:1;",Children=[new Div{Style="background:white;border-radius:7px;width:220px;padding:10px;",Children=[left]},new Div{Style="background:white;border-radius:7px;flex:1;min-width:0;min-height:0;display:flex;flex-direction:column;padding:10px;",Children=[center]},new Div{Id="PropertyPanelHost",Style="background:white;border-radius:7px;width:280px;padding:10px;overflow:auto;",Children=[Column(Row(new AwA.FluentUI.Button("控件属性",_=>showWindowOptions.Value=false){Id="ShowControlProperties"},new AwA.FluentUI.Button("窗口 / 画布",_=>showWindowOptions.Value=true){Id="ShowWindowProperties"}),showWindowOptions.Value?WindowOptionsEditor():Column(items.ToArray()))]}]},
    Label(status.Value)]};
  }
 }
}















