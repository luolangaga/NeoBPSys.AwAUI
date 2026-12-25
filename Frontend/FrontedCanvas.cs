// Native AwAUI rendering counterpart for the GPL V3 frontend layouts.
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using AwAUI.Text;
using System.Globalization;
using System.Text.Json;
namespace NeoBPSys.AwAUI.Frontend;
public static class FrontedWindowHost
{
 sealed class LiveWindow(FrontedCanvas canvas,string? behaviorPath,Action? visibilityChanged)
 {
  public FrontedCanvas Canvas{get;}=canvas;
  public string? BehaviorPath{get;set;}=behaviorPath;
  public bool Visible{get;set;}=true;
  public Action? VisibilityChanged{get;}=visibilityChanged;
 }
 static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window,LiveWindow> Windows=new();
 static FrontedBehaviorRuntime? LoadRuntime(string? path)=>path is not null&&File.Exists(path)?FrontedBehaviorRuntime.Load(path):null;
 public static bool IsShowing(Window window)=>Windows.TryGetValue(window,out var live)&&live.Visible;
 public static void Dispatch(Window window,string eventType,IReadOnlyDictionary<string,object?> payload,string? source=null){if(Windows.TryGetValue(window,out var live)&&live.Visible)live.Canvas.BehaviorRuntime?.Dispatch(eventType,payload,source);}
 // Keep actual HWND (and therefore capture identity and dragged position) while hidden.
 public static void Hide(Window window){if(!Windows.TryGetValue(window,out var live)||!live.Visible)return;live.Visible=false;live.Canvas.SuspendLive();window.Hide();live.VisibilityChanged?.Invoke();}
 public static void Show(Window window){if(!Windows.TryGetValue(window,out var live))return;if(!live.Visible){live.Canvas.ResumeLive(LoadRuntime(live.BehaviorPath));live.Visible=true;window.Show();live.VisibilityChanged?.Invoke();}else window.Show();}
 public static Point PositionForReload(Window window,FrontedLayout next)
 {
  var position=window.Position;if(!Windows.TryGetValue(window,out var live))return position;
  var current=live.Canvas.Layout.WindowSettings;double? oldX=current.OptNum("WindowLeft"),oldY=current.OptNum("WindowTop"),newX=next.WindowSettings.OptNum("WindowLeft"),newY=next.WindowSettings.OptNum("WindowTop");
  return new Point(newX.HasValue&&newX!=oldX?(float)newX.Value:position.X,newY.HasValue&&newY!=oldY?(float)newY.Value:position.Y);
 }
 // Same transparent source: keep actual HWND, update layout/resource/behavior generation.
 // False indicates a native source-affecting transparency change (caller recreates HWND).
 public static bool Reload(Window window,FrontedLayout layout,FrontedResourceResolver resources,string? behaviorPath)
 {
  if(!Windows.TryGetValue(window,out var live))return false;
  var before=live.Canvas.Layout;if(before.AllowsTransparency!=layout.AllowsTransparency)return false;
  var pos=PositionForReload(window,layout);var runtime=live.Visible?LoadRuntime(behaviorPath):null;
  live.Canvas.ReplaceLiveLayout(layout,resources,runtime);live.BehaviorPath=behaviorPath;
  if(before.WindowWidth!=layout.WindowWidth||before.WindowHeight!=layout.WindowHeight)window.Resize(new Size((float)layout.WindowWidth,(float)layout.WindowHeight));
  if(before.Topmost!=layout.Topmost)window.Topmost=layout.Topmost;
  if(window.Position!=pos)window.Position=pos;
  window.Title=layout.DisplayName();return true;
 }
 public static void Close(Window window){if(Windows.TryGetValue(window,out var live)){live.Canvas.SuspendLive();Windows.Remove(window);}window.Close();}
 public static Window Open(string layoutPath,string resourceRoot,IFrontedBindingSource bindings,bool isBo3=false)
  =>Open(FrontedLayout.Load(layoutPath,isBo3),new FrontedResourceResolver(resourceRoot),bindings,behaviorPath:Path.Combine(resourceRoot,"FrontedBehaviors",Path.GetFileNameWithoutExtension(layoutPath)+".behaviors.json"));
 public static Window Open(FrontedLayout layout,FrontedResourceResolver resources,IFrontedBindingSource bindings,bool activate=true,string? behaviorPath=null,Point? positionOverride=null,Action? visibilityChanged=null,bool initiallyVisible=true)
 {
  ArgumentNullException.ThrowIfNull(layout);ArgumentNullException.ThrowIfNull(resources);ArgumentNullException.ThrowIfNull(bindings);
  // Original WPF uses WindowStyle.None / NoResize; its entire overlay is the native drag area.
  var o=new WindowOptions{ Title=layout.DisplayName(),Size=new Size((float)layout.WindowWidth,(float)layout.WindowHeight),
   Topmost=layout.Topmost,Resizable=false,CanActivate=activate,ShowInTaskbar=true,ShowActivated=activate,
   Decorations=WindowDecorations.None,
   TransparentBackground=layout.AllowsTransparency,StartupLocation=WindowStartupLocation.CenterScreen };
  if(layout.WindowSettings.OptNum("WindowLeft") is double x&&layout.WindowSettings.OptNum("WindowTop") is double y)
  { o.Position=new Point((float)x,(float)y);o.StartupLocation=WindowStartupLocation.Manual; }
  if(positionOverride is {} pos){o.Position=pos;o.StartupLocation=WindowStartupLocation.Manual;}
  var w=new Window(o);
  w.NonClientHitTest=_=>WindowHitTestKind.Caption;
  var runtime=initiallyVisible?LoadRuntime(behaviorPath):null;
  var canvas=new FrontedCanvas{Layout=layout,Resources=resources,Bindings=bindings,InitialWidth=layout.WindowWidth,InitialHeight=layout.WindowHeight,BehaviorRuntime=runtime};
  Windows.Add(w,new(canvas,behaviorPath,visibilityChanged){Visible=initiallyVisible});w.Content=canvas;if(!initiallyVisible)canvas.SuspendLive();
  w.Closing+=()=>{if(Windows.TryGetValue(w,out _)){Hide(w);return false;}return true;};
  w.Closed+=_=>Windows.Remove(w);
  if(initiallyVisible)w.Show();return w;
 }
}
public sealed partial class FrontedCanvas : Component
{
 public required FrontedLayout Layout {get;set;}
 public required FrontedResourceResolver Resources {get;set;}
 public required IFrontedBindingSource Bindings {get;set;}
 public double InitialWidth{get;set;}
 public double InitialHeight{get;set;}
 public Action<string>? UnsupportedControl {get;set;}
 public Action<string>? OnError {get;set;}
 public Action<string>? FontRegistered {get;set;}
 public bool TrackWindowSize {get;set;}=true;
 public IDictionary<string,Ref<Element>>? DesignerPreviewRefs{get;set;}
 readonly State<int> revision=new(0);
 readonly State<double> width=new(0),height=new(0);
 readonly Dictionary<string,ImageSource> imageSources=new(StringComparer.OrdinalIgnoreCase);
 readonly HashSet<string> unsupported=new(StringComparer.Ordinal);
 bool mounted,suspended;
 int queued;
 protected override void OnMount()
 {
  mounted=true;
  // A transparent Win32 composition swap chain still needs a transparent AwA app root.
  if(TrackWindowSize&&Layout.AllowsTransparency&&Root?.RootElement is {} rootElement){rootElement.SetStyleOverride("background-color","transparent");rootElement.SetStyleOverride("background","transparent");}
  if(TrackWindowSize && Root is {} root)root.LayoutCompleted+=OnLayout;
  RegisterFonts();
  if(!suspended){Bindings.Changed+=Changed;Changed();AttachBehaviors();}
 }
 internal void ReplaceLiveLayout(FrontedLayout layout,FrontedResourceResolver resources,FrontedBehaviorRuntime? runtime)
 {
  DetachBehaviors();Layout=layout;Resources=resources;InitialWidth=layout.WindowWidth;InitialHeight=layout.WindowHeight;
  imageSources.Clear();tints.Clear();unsupported.Clear();BehaviorRuntime=runtime;
  if(mounted&&!suspended){RegisterFonts();AttachBehaviors();Changed();}
 }
 internal void SuspendLive(){if(suspended)return;suspended=true;if(mounted)Bindings.Changed-=Changed;DetachBehaviors();BehaviorRuntime=null;}
 internal void ResumeLive(FrontedBehaviorRuntime? runtime){if(!suspended){runtime?.Dispose();return;}suspended=false;BehaviorRuntime=runtime;if(mounted){Bindings.Changed+=Changed;AttachBehaviors();Changed();}}
 protected override void OnUnmount()
 {
  mounted=false;if(!suspended)Bindings.Changed-=Changed;DetachBehaviors();
  if(Root is {} root)root.LayoutCompleted-=OnLayout;
  imageSources.Clear();tints.Clear();
 }
 void OnLayout(UIRoot root)
 {
  if(suspended)return;
  if(root.Host is not {} host)return;
  var s=host.Window.ClientSize;if(s.Width<=0||s.Height<=0)return;
  if(Math.Abs(s.Width-width.Peek())>.05||Math.Abs(s.Height-height.Peek())>.05)
    Reactive.Batch(()=>{width.Value=s.Width;height.Value=s.Height;});
 }
 void Changed()
 {
  // All callbacks are posted onto the owning UI loop; burst updates collapse to one rebuild.
  if(!mounted||suspended||Root?.Host?.Dispatcher is not {} dispatcher||Interlocked.Exchange(ref queued,1)!=0)return;
  try{dispatcher.Post(()=>{Interlocked.Exchange(ref queued,0);if(mounted&&!suspended)revision.Value++;});}catch{Interlocked.Exchange(ref queued,0);}
 }
 void RegisterFonts()
 {
  if(Root?.TextEngine?.Fonts is not {} fonts)return;
  // Resource root is the app's original Resources directory; local assets stay in the reference tree.
  var fontDir=Path.Combine(Path.GetDirectoryName(Resources.ResourceRoot)??Resources.ResourceRoot,"Assets","Fonts");
  var fontDirs=new List<string>{fontDir};if(Resources.PackageRoot is {} packageRoot)fontDirs.Add(Path.Combine(packageRoot,"resources","fonts"));
  foreach(var f in fontDirs.Where(Directory.Exists).SelectMany(d=>Directory.EnumerateFiles(d)).Where(p=>new[]{".ttf",".otf",".ttc"}.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase)).Take(128))
  try{fonts.Register(FontSource.FromFile(f));FontRegistered?.Invoke(f);}catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException){OnError?.Invoke("Font: "+Path.GetFileName(f));}
 }
 protected override Node Build()
 {
  _=revision.Value;
  double w=width.Value>0?width.Value:InitialWidth>0?InitialWidth:Layout.WindowWidth;
  double h=height.Value>0?height.Value:InitialHeight>0?InitialHeight:Layout.WindowHeight;
  var v=FrontedViewport.Fit(Layout,w,h);
  var nodes=new List<Node>();
  if(Resources.Resolve(Layout.BackgroundImage) is string bg)
   nodes.Add(ImageNode(bg,Layout.CanvasWidth*v.ScaleX,Layout.CanvasHeight*v.ScaleY,"Fill",Pos(v.OriginX,v.OriginY,Layout.CanvasWidth*v.ScaleX,Layout.CanvasHeight*v.ScaleY),"background",false));
  int ordinal=1;
  foreach(var c in Layout.Controls.Where(c=>c.Visible))
  {
   var node=RenderBehaviorControl(c,v,ordinal++);
   if(node!=null){if(DesignerPreviewRefs is {} map&&node is ElementNode el){if(!map.TryGetValue(c.Name,out var rf))map[c.Name]=rf=new Ref<Element>();el.Ref=rf;}nodes.Add(node);}
  }
  if(BehaviorRuntime!=null)Root?.RequestAfterLayout(ApplyBehaviorVisuals);
  return new Div{Style=F($"position:relative;width:{w}px;height:{h}px;overflow:hidden;background-color:{FrontedText.Color(Layout.BackgroundColor)};"),Children=[..nodes]};
 }
 static string F(FormattableString f)=>f.ToString(CultureInfo.InvariantCulture);
 static string Pos(double x,double y,double? w,double? h)=>F($"position:absolute;left:{x}px;top:{y}px;")+(w.HasValue?F($"width:{Math.Max(0,w.Value)}px;"):"")+(h.HasValue?F($"height:{Math.Max(0,h.Value)}px;"):"");
 static string SafeFont(string? font)
 {
  if(string.IsNullOrWhiteSpace(font))return "sans-serif";
  var s=font[(font.LastIndexOf('#')+1)..].Trim();
  if(s.Length==0||s.Length>150||s.Any(c=>c is '\'' or '"' or ';' or '{' or '}' or '\n' or '\r' or '\\'))return "sans-serif";
  return "'"+s+"',sans-serif";
 }
 static string Alignment(string? alignment)=>alignment switch{"Right"=>"flex-end","Bottom"=>"flex-end","Center"=>"center","Stretch"=>"stretch",_=>"flex-start"};
 static string TextAlign(string? a)=>a switch{"Right"=>"right","Center"=>"center","Justify"=>"justify",_=>"left"};
 static string Fit(string? stretch)=>stretch switch{"Uniform"=>"contain","UniformToFill"=>"cover","None"=>"none",_=>"fill"};
 ImageSource? ImageAt(string path)
 {
  if(!File.Exists(path))return null;
  if(imageSources.TryGetValue(path,out var image))return image;
  try{image=ImageSource.FromFile(path);if(imageSources.Count>=256)imageSources.Clear();imageSources[path]=image;return image;}
  catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){OnError?.Invoke("Image: "+Path.GetFileName(path));return null;}
 }
 Node ImageNode(string path,double? w,double? h,string? stretch,string style,string key,bool gray)
 {
  if(ImageAt(path) is not {} source)return new Div{Key=key,Style=style};
  return new Image{Key=key,Source=source,Width=w is >0?(float)w.Value:0,Height=h is >0?(float)h.Value:0,
    Style=style+"object-fit:"+Fit(stretch)+";"+(gray?"filter:grayscale(100%);":"")};
 }
 string ResolveColor(JsonElement r,string key,string? pathKey=null,string fallback="transparent")
 {
  var path=pathKey==null?null:r.Str(pathKey);
  return FrontedText.Color(path!=null?Bindings.ResolveNative(path) as string??r.Str(key):r.Str(key),fallback);
 }
 bool Visibility(JsonElement r,string modeKey,string pathKey,bool defaultVisible)
 {
  var mode=r.Str(modeKey);if(mode=="Always")return true;
  var path=r.Str(pathKey);
  if(path!=null&&Bindings.ResolveNative(path) is bool b)
   return mode=="VisibleWhenFalse"?!b:b;
  return defaultVisible;
 }
 string Effects(JsonElement r,FrontedViewport v)
 {
  var scale=Math.Min(v.ScaleX,v.ScaleY);
  string s="";
  if(r.Flag("IsGaussianBlurEnabled"))s+=F($"filter:blur({Math.Clamp(r.Num("GaussianBlurRadius"),0,100)*scale}px);");
  if(r.Flag("IsShadowEnabled")){
   var dir=r.Num("ShadowDirection",315)*Math.PI/180;var depth=Math.Clamp(r.Num("ShadowDepth",5),0,100)*scale;
   s+=F($"box-shadow:{Math.Cos(dir)*depth}px {-Math.Sin(dir)*depth}px {Math.Clamp(r.Num("ShadowRadius",5),0,100)*scale}px {FrontedText.Color(r.Str("ShadowColor"),"#000")};");
  }
  return s;
 }
 Node? Control(FrontedControl c,FrontedViewport v,int z,string? overridePlacement=null)
 {
  var r=c.Raw;var w=c.Width*v.ScaleX;var h=c.Height*v.ScaleY;
  string placement=overridePlacement??(Pos(v.X(c.X),v.Y(c.Y),w,h)+F($"z-index:{z};")+Effects(r,v));
  switch(c.Type)
  {
   case "Text":
   case "LocalizedText":
   case "MapNameText":
    return RenderText(c.Name,r,c.Type=="MapNameText"?Bindings.GetMapNameText(r):FrontedText.Resolve(r,Bindings,true),placement,v);
   case "GameProgressText":
    return RenderProgressText(c.Name,r,Bindings.GetGameProgressText(r),placement,v);
   case "Image":
   case "BorderedImage":
    return RenderImage(c,placement,v);
   case "Rectangle":
   case "Polygon":
    return RenderShape(c,placement,v);
   case "BackgroundTintRectangle":
   case "BackgroundTintPolygon":
    return RenderTint(c,placement,v);
   case "GlobalScoreRow":
    return RenderScoreRow(c,placement,v);
   case "MapV2Display":
    return RenderMap(c,placement,v);
   case "TalentTraitDisplay":
    return RenderTalent(c,placement,v);
   default:
    if(unsupported.Add(c.Type))UnsupportedControl?.Invoke(c.Type);
    return null;
  }
 }
 Node RenderText(string key,JsonElement r,string text,string placement,FrontedViewport v)
 {
  string color=ResolveColor(r,"Color","ColorBindingPath","#fff");
  string align=TextAlign(r.Str("TextAlignment"));
  double font=Math.Max(1,r.Num("FontSize",16))*Math.Min(v.ScaleX,v.ScaleY);
  string weight=r.Str("FontWeight") switch {"Bold"=>"700","SemiBold" or "DemiBold"=>"600","ExtraBold"=>"800","Black"=>"900","Light"=>"300",_=>"400"};
  string wrapping=r.Str("TextWrapping")=="NoWrap"?"white-space:nowrap;":"white-space:pre-wrap;";
  if(r.OptNum("Height") is null)placement+=F($"min-height:{Math.Ceiling(font*1.4)}px;");
  var margin=F($"margin:{r.Num("ContentMarginTop")*v.ScaleY}px {r.Num("ContentMarginRight")*v.ScaleX}px {r.Num("ContentMarginBottom")*v.ScaleY}px {r.Num("ContentMarginLeft")*v.ScaleX}px;");
  return new Div{Key=key,Style=placement+"display:flex;flex-direction:column;justify-content:"+Alignment(r.Str("VerticalAlignment"))+";align-items:stretch;overflow:hidden;background-color:"+ResolveColor(r,"BackgroundColor")+";",
    Children=[new Text(text){Style=F($"color:{color};font-family:{SafeFont(r.Str("FontFamily"))};font-weight:{weight};font-size:{font}px;text-align:{align};")+wrapping+margin}]};
 }
 Node RenderImage(FrontedControl c,string placement,FrontedViewport v)
 {
  var r=c.Raw;var path=r.Str("BindingPath");var value=path==null?null:Bindings.ResolveNative(path);
  FrontedImage? asset=value switch{FrontedImage a=>a,string s when Path.IsPathRooted(s)=>new FrontedImage(s),string s=>Resources.Resolve(s) is {} p?new FrontedImage(p):null,_=>null};
  asset??=Resources.Resolve(r.Str("ImagePath")) is {} staticPath?new FrontedImage(staticPath):null;
  if(BehaviorRuntime!=null&&r.Str("BehaviorGuid") is {} guid){if(BehaviorRuntime.IsExiting(guid)&&exitingImages.TryGetValue(guid,out var old))asset=old;else exitingImages[guid]=asset;}
  double? w=c.Width*v.ScaleX,h=c.Height*v.ScaleY;
  string radius=r.OptNum("CornerRadius") is {} rad?F($"border-radius:{Math.Max(0,rad)*Math.Min(v.ScaleX,v.ScaleY)}px;"):"";
  string clip=c.Type=="BorderedImage"||r.Flag("ClipToBounds")?"overflow:hidden;":"";
  var children=new List<Node>();
  if(asset is not null)
  {
   children.Add(ImageNode(asset.FilePath,w,h,r.Str("Stretch"),"width:100%;height:100%;","asset",asset.Grayscale));
   if(asset.OverlayPath is {} overlay)children.Add(ImageNode(overlay,w,h,"Fill","position:absolute;left:0;top:0;width:100%;height:100%;","asset-overlay",false));
  }
  if((r.Flag("Lockable")||r.Flag("BanLockAvailable"))&&Visibility(r,"LockVisibleWhen","LockVisibilityBindingPath",false)
   &&Resources.Resolve(r.Str("LockImagePath")??r.Str("BanLockImagePath")) is {} lockImage)
   children.Add(ImageNode(lockImage,w,h,r.Str("LockStretch"),"position:absolute;width:100%;height:100%;left:0;top:0;","lock",false));
  if((BehaviorRuntime is null||r.Str("BehaviorGuid") is not {} behaviorGuid||!BehaviorRuntime.HasTarget(behaviorGuid))&&(r.Flag("PickingBorder")||r.Flag("PickingBorderAvailable"))&&Visibility(r,"PickingBorderVisibleWhen","PickingBorderVisibilityBindingPath",r.Flag("PickingBorder"))&&Resources.Resolve(r.Str("PickingBorderImagePath")) is {} border)
   children.Add(ImageNode(border,w,h,r.Str("PickingBorderStretch"),"position:absolute;width:100%;height:100%;left:0;top:0;","picking",false));
  return new Div{Key=c.Name,Style=placement+radius+clip,Children=[..children]};
 }
 Node RenderShape(FrontedControl c,string placement,FrontedViewport v)
 {
  var r=c.Raw;bool tint=c.Type.StartsWith("BackgroundTint",StringComparison.Ordinal);
  string color=tint?ResolveColor(r,"TintColor","TintBindingPath"):ResolveColor(r,"FillColor","FillBindingPath","#fff");
  string s=placement+F($"border-radius:{Math.Max(0,r.Num("RadiusX"))*v.ScaleX}px;");
  if(r.Num("FillMode")==1||r.Str("FillMode")=="LinearGradient"||r.Flag("UseGradient"))
   s+=F($"background:linear-gradient({(r.Num("GradientAngle")+90)%360}deg,{ResolveColor(r,"FillColor",string.IsNullOrWhiteSpace(r.Str("FillBindingPath"))?"GradientStartBindingPath":"FillBindingPath","#fff")},{ResolveColor(r,"GradientEndColor","GradientEndBindingPath")});");
  else s+="background-color:"+color+";";
  if(r.Num("StrokeThickness")>0)s+=F($"border:{r.Num("StrokeThickness")*Math.Min(v.ScaleX,v.ScaleY)}px solid {ResolveColor(r,"StrokeColor")};");
  if(c.Type.EndsWith("Polygon",StringComparison.Ordinal))
  {
   var pts=r.Items("Points").Select(p=>F($"{Math.Clamp(p.Num("X"),0,1)*100}% {Math.Clamp(p.Num("Y"),0,1)*100}%")).ToArray();
   if(pts.Length>=3)s+="clip-path:polygon("+string.Join(",",pts)+");";
  }
  return new Div{Key=c.Name,Style=s};
 }
 Node RenderTalent(FrontedControl c,string placement,FrontedViewport v)
 {
  var r=c.Raw;var kind=r.Str("DisplayKind")??"";int player=(int)r.Num("PlayerIndex",0);double size=Math.Max(1,r.Num("IconSize",32))*Math.Min(v.ScaleX,v.ScaleY);
  var items=Bindings.ResolveTalent(kind,player);
  return new Div{Key=c.Name,Style=placement+"display:flex;flex-direction:row;align-items:"+Alignment(r.Str("VerticalAlignment"))+";justify-content:"+Alignment(r.Str("HorizontalAlignment"))+";"+F($"gap:{Math.Max(0,r.Num("IconGap"))*v.ScaleX}px;"),
   Children=[..items.Select((a,i)=>ImageNode(a.FilePath,size,size,"Uniform","","talent-"+i,a.Grayscale))]};
 }
 Node RenderMap(FrontedControl c,string placement,FrontedViewport v)
 {
  var r=c.Raw;string key=r.Str("MapKey")??"";var map=Bindings.ResolveMap(key);
  var items=new List<Node>();
  foreach(var part in r.Items("InternalParts"))
  {
   var pi=(int)part.Num("Part",-1);var w=part.Num("Width")*v.ScaleX;var h=part.Num("Height")*v.ScaleY;
   var p=Pos(part.Num("X")*v.ScaleX,part.Num("Y")*v.ScaleY,w,h);
   switch(pi)
   {
    case 0: items.Add(MapText("team",map?.TeamName??"",r,"TeamName",p,v));break;
    case 1:
     var img=map?.Image?.FilePath??Resources.Resolve("map/"+key+".png");
     if(img!=null)items.Add(new Div{Key="map-card",Style=p+"border-radius:8px;overflow:hidden;"+F($"border:2px solid {ResolveColor(r,map?.IsBanned==true?"MapBorderBannedColor":"MapBorderNormalColor")};"),Children=[ImageNode(img,w,h,"UniformToFill","width:100%;height:100%;","map-image",map?.IsBanned==true)]});
     break;
    case 2:items.Add(MapText("name",map?.MapName??key,r,"MapName",p,v));break;
    case 3:items.Add(MapText("camp",map?.CampName??"",r,"CampName",p,v));break;
    case 4:
     if((BehaviorRuntime is null||r.Str("BehaviorGuid") is not {} behaviorGuid||!BehaviorRuntime.HasTarget(behaviorGuid))&&map?.IsPicking==true&&Resources.Resolve(r.Str("PickingBorderImagePath")) is {} picking)items.Add(ImageNode(picking,w,h,"Fill",p,"map-picking",false));
     break;
   }
  }
  return new Div{Key=c.Name,Style=placement+"overflow:hidden;",Children=[..items]};
 }
 Node MapText(string key,string text,JsonElement r,string prefix,string placement,FrontedViewport v)
 {
  double font=r.Num(prefix+"FontSize",0);if(font<=0)font=prefix=="MapName"?14:prefix=="CampName"?20:16;font*=Math.Min(v.ScaleX,v.ScaleY);
  return new Div{Key=key,Style=placement+"display:flex;align-items:center;justify-content:center;"+(prefix=="MapName"?"background-color:#000;border-radius:4px;":""),Children=[new Text(text){Style=F($"font-size:{font}px;font-family:{SafeFont(r.Str(prefix+"FontFamily")??(prefix=="MapName"?"HYDiWRGJ":"Arial"))};color:{ResolveColor(r,prefix+"Color")};text-align:center;")}]};
 }
 Node RenderScoreRow(FrontedControl c,string placement,FrontedViewport v)
 {
  var r=c.Raw;var items=new List<Node>();var team=r.Str("TeamType")??"HomeTeam";
  foreach(var cell in r.Items("Cells").Where(x=>x.Str("Visibility") is not ("Collapsed" or "Hidden")))
  {
   var id=cell.Str("Id")??"";var data=Bindings.ResolveScore(team,id);
   var cw=cell.Num("Width")*v.ScaleX;var ch=cell.Num("Height")*v.ScaleY;
   var style=Pos(cell.Num("X")*v.ScaleX,cell.Num("Y")*v.ScaleY,cw,ch);
   var font=cell.Num("FontSize",r.Num("FontSize",24))*Math.Min(v.ScaleX,v.ScaleY);
   var color=FrontedText.Color(cell.Str("Color")??r.Str("Color"),"#000");
   var nodes=new List<Node>();
   bool showIcon=cell.Get("ShowCampIcon").ValueKind switch{JsonValueKind.True=>true,JsonValueKind.False=>false,_=>r.Flag("ShowCampIcon")};
   if(showIcon&&data?.Camp is {} camp&&Resources.Resolve("Resources/"+(camp.Equals("Hun",StringComparison.OrdinalIgnoreCase)?"hunIcon":"surIcon")+((cell.Str("CampIconColor")??r.Str("CampIconColor"))=="Black"?"_black":"")+".png") is {} icon)
     nodes.Add(ImageNode(icon,ch*.65,ch*.65,"Uniform","","camp",false));
   nodes.Add(new Text(data?.Text??""){Style=F($"font-size:{font}px;font-family:{SafeFont(cell.Str("FontFamily")??r.Str("FontFamily"))};color:{color};font-weight:{((cell.Str("FontWeight")??r.Str("FontWeight"))=="Bold"?700:400)};")});
   items.Add(new Div{Key=id,Style=style+"display:flex;flex-direction:row;justify-content:center;align-items:center;gap:3px;overflow:hidden;",Children=[..nodes]});
  }
  return new Div{Key=c.Name,Style=placement,Children=[..items]};
 }

 readonly Dictionary<string,(string Token,ImageSource? Source)> tints=new(StringComparer.Ordinal);
 Node RenderTint(FrontedControl c,string placement,FrontedViewport v)
 {
  var raw=c.Raw;var color=Bindings.ResolveNative(raw.Str("TintBindingPath")??"") as string??raw.Str("TintColor")??"#FFFFFFFF";
  var bg=Resources.Resolve(Layout.BackgroundImage);
  if(bg is null)return new Div{Key=c.Name,Style=placement+(raw.Flag("ShowMissingBackgroundPlaceholder")?"background-color:"+FrontedText.Color(color)+";":"")};
  string token=bg+"|"+color+"|"+raw.GetRawText(); 
  if(!tints.TryGetValue(c.Name,out var cache)||cache.Token!=token){
   var previous=cache.Source;tints[c.Name]=(token,previous);
   var dispatcher=Root?.Host?.Dispatcher;var layout=Layout;
   if(dispatcher is not null)_=Task.Run(()=>{
    ImageSource? rendered=null;
    try{rendered=FrontedTint.Create(bg,layout,c,color);}catch(Exception){ }
    dispatcher.Post(()=>{if(mounted&&!suspended&&tints.TryGetValue(c.Name,out var active)&&active.Token==token){tints[c.Name]=(token,rendered??previous);revision.Value++;}});
   });
   else tints.Remove(c.Name);
  }
  var source=tints.GetValueOrDefault(c.Name).Source;
  return source is null?new Div{Key=c.Name,Style=placement}:new Image{Key=c.Name,Source=source,
   Width=(float)((c.Width??0)*v.ScaleX),Height=(float)((c.Height??0)*v.ScaleY),Style=placement+"object-fit:fill;"+F($"border-radius:{raw.Num("RadiusX")*v.ScaleX}px;")};
 }


 Node RenderProgressText(string key,JsonElement r,string text,string placement,FrontedViewport v)
 {
  int mode=(int)r.Num("DisplayMode",0);if(mode!=6&&mode!=9&&mode!=2&&mode!=3&&mode!=4&&mode!=5&&mode!=10)return RenderText(key,r,text,placement,v);
  // Original RibbonGameOnly: display Game group without half text; default CJK upright.
  if(mode==6||mode==3){
   foreach(string suffix in new[]{"第一半场","第二半场","上半场","下半场","FIRST HALF","SECOND HALF","First Half","Second Half"})text=text.Replace(suffix,"",StringComparison.OrdinalIgnoreCase);
   text=text.Trim();
  }
  double font=Math.Max(1,r.Num("FontSize",16))*Math.Min(v.ScaleX,v.ScaleY);
  string color=ResolveColor(r,"Color","ColorBindingPath","#fff"),weight=r.Str("FontWeight") is "Bold"?"700":r.Str("FontWeight") is "SemiBold"?"600":"400";
  bool cjk=text.Any(c=>c>='\u2e80'&&c<='\uffef');
  var style=F($"font-family:{SafeFont(r.Str("FontFamily"))};font-size:{font}px;font-weight:{weight};color:{color};text-align:center;line-height:{font*1.25}px;");
  Node[] children=cjk||r.Num("LatinVerticalMode")==1?text.EnumerateRunes().Select(ch=>(Node)new Text(ch.ToString()){Style=style}).ToArray():
   [new Text(text){Style=style+F($"transform:rotate({(r.Num("VerticalDirection")==2?90:-90)}deg);white-space:nowrap;")}];
  return new Div{Key=key,Style=placement+"display:flex;flex-direction:column;justify-content:center;align-items:center;overflow:hidden;"+F($"gap:{r.Num("VerticalTextSpacing")*v.ScaleY}px;"),Children=[..children]};
 }

}






