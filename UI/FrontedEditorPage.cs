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
    pkg=FrontedPackage.LoadDirectory(packageDir.Value);resources=pkg.CreateResourceResolver(ResourceRoot);
   }else resources=new(ResourceRoot);
   var layout=LoadEditedLayout(key,pkg);
   var window=new Window(new WindowOptions{Title="前台布局设计器 — "+layout.DisplayName(),Size=new Size(1180,720),MinWidth=800,MinHeight=550,Resizable=true});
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
  protected override void OnMount(){if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);}
  static Node Label(string text)=>new Text(text){Style="font-size:12px;color:#555;"};
  static Node Button(string text,Action click)=>new AwA.FluentUI.Button(text,_=>click());
  static Node FieldBox(string label,string value,Action<string> changed,string width="100%"){var box=new FrontedInputField{Value=value,InputStyle="height:29px;width:"+width+";font-size:12px;",Changed=changed};return new Div{Style="flex-direction:column;gap:3px;",Children=[Label(label),box]};}
  static Div Column(params Node[] children)=>new(){Style="display:flex;flex-direction:column;gap:7px;",Children=[..children]};
  static Div Row(params Node[] children)=>new(){Style="display:flex;flex-direction:row;gap:6px;align-items:center;flex-wrap:wrap;",Children=[..children]};
  void Attempt(Action a){try{a();status.Value="已更新";update.Value++;}catch(Exception e){status.Value=e.Message;}}
  void Select(string name){selection.Value=name;
   var c=document.Layout.Controls.FirstOrDefault(c=>c.Name==name);
   if(c!=null){x=c.X.ToString(CultureInfo.InvariantCulture);y=c.Y.ToString(CultureInfo.InvariantCulture);w=c.Width?.ToString(CultureInfo.InvariantCulture)??"";h=c.Height?.ToString(CultureInfo.InvariantCulture)??"";newName=name+"_Copy";}
   update.Value++;
  }
  static double Number(string s)=>double.Parse(s,CultureInfo.InvariantCulture);
  void Save(){
   var p=Path.GetFullPath(savePath.Value);if(!string.Equals(Path.GetExtension(p),".json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请使用 .json 文件。");
   Directory.CreateDirectory(Path.GetDirectoryName(p)!);document.SaveNew(p);saved(p);status.Value="已保存新文件："+p;
   // Subsequent edits get a new filename; never overwrite upstream/another edited file.
   savePath.Value=Path.Combine(Path.GetDirectoryName(p)!,Path.GetFileNameWithoutExtension(p)+"-next.json");
  }

  Element? dragged;long dragId;double startX,startY,dragDx,dragDy,dragScale;FrontedControl? dragControl;bool resizing;
  Node HitBox(FrontedControl item,double scale,bool resize=false)
  {
   var sel=item.Name==selection.Value;double left=item.X*scale,top=item.Y*scale,width=Math.Max(8,(item.Width??30)*scale),height=Math.Max(8,(item.Height??20)*scale);
   if(resize){left+=width-9;top+=height-9;width=9;height=9;}
   return new Div{Key=(resize?"resize-":"hit-")+item.Name,Style=FormattableString.Invariant($"position:absolute;z-index:{(resize?20000:10000+item.ZIndex)};left:{left}px;top:{top}px;width:{width}px;height:{height}px;border:{(sel?"1px solid #2f94ff":"1px solid transparent")};background:{(resize?"#2f94ff":"transparent")};cursor:{(resize?"nwse-resize":"move")};"),OnPointerDown=e=>{
    if(e.CurrentTarget is not {} el)return;dragged=el;dragId=e.PointerId;startX=e.Position.X;startY=e.Position.Y;dragDx=dragDy=0;dragScale=scale;dragControl=item;resizing=resize;
    try{el.SetPointerCapture(e.PointerId);}catch{dragged=null;dragControl=null;}
    e.PreventDefault();e.StopPropagation();
   },OnPointerMove=e=>{
    if(dragged is null||dragId!=e.PointerId)return;
    dragDx=e.Position.X-startX;dragDy=e.Position.Y-startY;
    dragged.SetStyleOverride("transform",FormattableString.Invariant($"translate({dragDx}px,{dragDy}px)"));
    Root?.Host?.RequestFrame();e.PreventDefault();
   },OnPointerUp=e=>{
    if(dragged is not {} el||dragId!=e.PointerId||dragControl is not {} source)return;
    dragged=null;dragControl=null;
    if(el.HasPointerCapture(e.PointerId))el.ReleasePointerCapture(e.PointerId);
    el.SetStyleOverride("transform","none");
    if(Math.Abs(dragDx)+Math.Abs(dragDy)>1)Attempt(()=>{
     if(resizing)document.Move(source.Name,source.X,source.Y,Math.Max(1,(source.Width??20)+dragDx/dragScale),Math.Max(1,(source.Height??20)+dragDy/dragScale));
     else document.Move(source.Name,source.X+dragDx/dragScale,source.Y+dragDy/dragScale);
    });
    Select(source.Name);e.PreventDefault();e.StopPropagation();
   },OnPointerCancel=e=>{
    if(dragged is not {} el||dragId!=e.PointerId)return;dragged=null;dragControl=null;el.SetStyleOverride("transform","none");
    if(el.HasPointerCapture(e.PointerId))el.ReleasePointerCapture(e.PointerId);
   }};
  }

  protected override Node Build(){
   _=update.Value;var layout=document.Layout;
   if(!initialized){initialized=true;selection.Value=layout.Controls.FirstOrDefault()?.Name??"";var first=layout.Controls.FirstOrDefault();if(first!=null){x=first.X.ToString(CultureInfo.InvariantCulture);y=first.Y.ToString(CultureInfo.InvariantCulture);w=first.Width?.ToString(CultureInfo.InvariantCulture)??"";h=first.Height?.ToString(CultureInfo.InvariantCulture)??"";newName=first.Name+"_Copy";}background=layout.BackgroundImage??"";}
   var c=layout.Controls.FirstOrDefault(c=>c.Name==selection.Value);
   var controls=layout.Controls.Where(c=>string.IsNullOrWhiteSpace(query.Value)||c.Name.Contains(query.Value,StringComparison.OrdinalIgnoreCase)||c.Type.Contains(query.Value,StringComparison.OrdinalIgnoreCase)).Select(c=>new Div{Style="padding:6px;border-radius:4px;background:"+(c.Name==selection.Value?"#cfe5ff":"#f5f6f7")+";cursor:pointer;",OnClick=_=>Select(c.Name),Children=[Label(c.Name+" · "+c.Type)]});
   var left=TourTarget(Column(Label("控件树"),FieldBox("搜索",query.Value,s=>query.Value=s),new Div{Style="height:540px;overflow:auto;display:flex;flex-direction:column;gap:2px;",Children=[..controls],Id="LayerPanelScrollViewer"}),"LayerPanelHostGrid");
   var paneW=550d;var paneH=Math.Min(440,paneW*layout.CanvasHeight/layout.CanvasWidth);paneW=Math.Min(paneW,paneH*layout.CanvasWidth/layout.CanvasHeight);
   var preview=new FrontedCanvas{Key="preview-"+update.Value,Layout=layout,Resources=resources,Bindings=bindings,InitialWidth=paneW,InitialHeight=paneH,TrackWindowSize=false};
   var items=new List<Node>{Label("属性编辑"),Label(c?.Name??"未选择控件"),Row(FieldBox("X",x,s=>x=s,"90px"),FieldBox("Y",y,s=>y=s,"90px")),Row(FieldBox("宽度",w,s=>w=s,"90px"),FieldBox("高度",h,s=>h=s,"90px")),
    Row(Button("应用位置 / 尺寸",()=>Attempt(()=>document.Move(selection.Value,Number(x),Number(y),string.IsNullOrWhiteSpace(w)?null:Number(w),string.IsNullOrWhiteSpace(h)?null:Number(h)))),Button("切换可见性",()=>Attempt(()=>document.Set(selection.Value,"Visibility",JsonValue.Create(c?.Visible==true?"Collapsed":"Visible"))))),
    FieldBox("新控件名称",newName,s=>newName=s),Row(Button("复制",()=>Attempt(()=>{document.Duplicate(selection.Value,newName);Select(newName);})),Button("新建文本",()=>Attempt(()=>{document.Add(newName,new JsonObject{["ControlType"]="Text",["Text"]="新文本",["Left"]=0,["Top"]=0,["Width"]=180,["Height"]=40,["ZIndex"]=99,["Color"]="#FFFFFFFF",["FontSize"]=22});Select(newName);})),Button("移除",()=>Attempt(()=>{document.Remove(selection.Value);Select(document.Layout.Controls.FirstOrDefault()?.Name??"");}))),
    Label("高级属性（JSON 值，保留原格式）"),FieldBox("属性名",customProperty,s=>customProperty=s),FieldBox("值，如 \"Center\" 或 24",customValue,s=>customValue=s),Button("写入属性",()=>Attempt(()=>document.Set(selection.Value,customProperty,JsonNode.Parse(customValue)))),
    FieldBox("背景资源 URI",background,s=>background=s),Button("应用背景",()=>Attempt(()=>{if(!string.IsNullOrWhiteSpace(background)&&resources.Resolve(background)==null)throw new InvalidDataException("资源不存在或路径不安全。请填写原版 Resources/… 或当前包 bpui://… URI");document.SetBackground(string.IsNullOrWhiteSpace(background)?null:background);})),
    Label("窗口尺寸："+layout.WindowWidth+" × "+layout.WindowHeight),FieldBox("保存路径（新文件）",savePath.Value,s=>savePath.Value=s),Button("另存布局",()=>Attempt(Save)),Button("导出 .bpui",()=>Attempt(()=>{var p=Path.ChangeExtension(savePath.Value,".bpui");Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(p))!);export(p,document.Layout);status.Value="已导出："+p;}))};
   if(c!=null)items.Insert(2,BindingTools(c));
   var handles=new List<Node>{preview};var scale=paneW/layout.CanvasWidth;handles.AddRange(layout.Controls.Where(c=>c.Visible).Select(c=>HitBox(c,scale)));if(c!=null)handles.Add(HitBox(c,scale,true));
   var layer=new Div{Id="PreviewWorkspace",Style=FormattableString.Invariant($"position:relative;width:{paneW}px;height:{paneH}px;overflow:hidden;"),Children=[..handles]};
   var center=Column(Label("实时预览（拖动选择框移动，右下角调整大小）"),new Div{Style="display:flex;justify-content:center;align-items:center;height:470px;background:#252a32;border-radius:7px;",Children=[layer]},Label($"逻辑画布 {layout.CanvasWidth} × {layout.CanvasHeight}；{layout.Controls.Count} 个控件"));
   return new Div{Style="padding:14px;gap:9px;background:#edf1f5;display:flex;flex-direction:column;width:100%;height:100%;",Children=[
    Row(new Text("前台布局设计器"){Style="font-size:20px;color:#161d27;font-weight:600;"},Button("撤销",()=>Attempt(()=>{document.Undo();Select(selection.Value);})),Button("重做",()=>Attempt(()=>{document.Redo();Select(selection.Value);})),Button(document.IsBo3?"BO3":"默认 / BO5",()=>Attempt(()=>{document.IsBo3=!document.IsBo3;Select(selection.Value);})),Button("创建 BO3 独立布局",()=>Attempt(()=>document.EnableBo3(true))),TourTarget(Button("行为图",openBehaviors),"BehaviorPanelHost"),TourTarget(Button("另存布局",()=>Attempt(Save)),"SaveLayoutButton"),TourTarget(Button("Help",()=>status.Value="Select controls and drag the preview, edit properties, save a new layout."),"DesignerHelpButton")),
    new Div{Style="display:flex;flex-direction:row;gap:10px;min-height:0;flex:1;",Children=[new Div{Style="background:white;border-radius:7px;width:220px;padding:10px;",Children=[left]},new Div{Style="background:white;border-radius:7px;flex:1;padding:10px;",Children=[center]},new Div{Id="PropertyPanelHost",Style="background:white;border-radius:7px;width:280px;padding:10px;overflow:auto;",Children=[Column(items.ToArray())]}]},
    Label(status.Value)]};
  }
 }
}











