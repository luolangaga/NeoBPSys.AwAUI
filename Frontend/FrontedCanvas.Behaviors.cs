using AwAUI;
using AwAUI.UI;
using System.Globalization;
using System.Text.Json;
namespace NeoBPSys.AwAUI.Frontend;
public sealed partial class FrontedCanvas
{
 public FrontedBehaviorRuntime? BehaviorRuntime {get;set;}
 sealed record VisualTarget(Ref<Element> Node,string Guid,string? Part,string Layer,double W,double H,double SX,double SY,float BaseOpacity,bool InitiallyVisible);
 readonly Dictionary<string,VisualTarget> visuals=new(StringComparer.Ordinal);
 readonly Dictionary<string,FrontedImage?> exitingImages=new(StringComparer.Ordinal);
 readonly HashSet<string> exiting=new(StringComparer.Ordinal);
 int visualQueued;
 void AttachBehaviors(){if(BehaviorRuntime is not null){BehaviorRuntime.Changed+=BehaviorChanged;BehaviorChanged();}}
 void DetachBehaviors(){if(BehaviorRuntime is not null){BehaviorRuntime.Changed-=BehaviorChanged;BehaviorRuntime.Dispose();}visuals.Clear();exitingImages.Clear();exiting.Clear();}
 void BehaviorChanged()
 {
  if(!mounted||suspended||Root?.Host?.Dispatcher is not {} dispatcher||Interlocked.Exchange(ref visualQueued,1)!=0)return;
  dispatcher.Post(()=>{
   Interlocked.Exchange(ref visualQueued,0);if(!mounted||BehaviorRuntime is null)return;bool rebuild=false;
   foreach(var c in Layout.Controls){var g=c.Raw.Str("BehaviorGuid");if(g is null||!BehaviorRuntime.HasTarget(g))continue;
    var isExit=BehaviorRuntime.IsExiting(g);if(isExit){if(exiting.Add(g))rebuild=true;}else if(exiting.Remove(g))rebuild=true;
   }
   if(rebuild)revision.Value++;
   ApplyBehaviorVisuals();
  });
 }
 Ref<Element> BindTarget(string guid,string? part,string layer,double w,double h,FrontedViewport v,float opacity=1,bool visible=true)
 {
  var key=guid+"|"+part+"|"+layer;
  var rf=visuals.TryGetValue(key,out var old)?old.Node:new Ref<Element>();
  visuals[key]=new(rf,guid,part,layer,w,h,v.ScaleX,v.ScaleY,opacity,visible);return rf;
 }
 static double ParseValue(string? text,double fallback,double percentBase){
  if(string.IsNullOrWhiteSpace(text))return fallback;
  if(text.EndsWith('%')&&double.TryParse(text.AsSpan(0,text.Length-1),NumberStyles.Float,CultureInfo.InvariantCulture,out var p))return p*percentBase/100;
  return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out p)&&double.IsFinite(p)?p:fallback;
 }
 void ApplyBehaviorVisuals()
 {
  if(BehaviorRuntime is null)return;
  foreach(var target in visuals.Values){
   if(target.Node.Current is not {} el||!el.IsAttached)continue;
   var state=BehaviorRuntime.Visual(target.Guid,target.Part,target.Layer);
   double sx=target.SX,sy=target.SY,w=target.W,h=target.H;
   var offsetX=ParseValue(state.GetValueOrDefault("VisualOffsetX"),0,w/sx)*sx;
   var opacity=(float)Math.Clamp(ParseValue(state.GetValueOrDefault("Opacity"),target.BaseOpacity,1),0,1);
   var visibility=state.GetValueOrDefault("Visibility");if(visibility is "Hidden" or "Collapsed"||visibility is null&&!target.InitiallyVisible)opacity=0;
   var left=Math.Clamp(ParseValue(state.GetValueOrDefault("ClipInsetLeft"),0,w/sx)*sx,0,w);
   var right=Math.Clamp(ParseValue(state.GetValueOrDefault("ClipInsetRight"),0,w/sx)*sx,0,w-left);
   var props=VisualProps.Identity;props.TranslateX=(float)offsetX;props.Opacity=opacity;
   if(left+right>0)props.ClipRect=new Rect((float)left,0,(float)Math.Max(0,w-left-right),(float)h);
   el.SetVisualOverride(in props);
  }
  Root?.Host?.RequestFrame();
 }
 Node? RenderBehaviorControl(FrontedControl c,FrontedViewport v,int z)
 {
  var guid=c.Raw.Str("BehaviorGuid");if(BehaviorRuntime is null||guid is null||!BehaviorRuntime.HasTarget(guid)||c.Width is null||c.Height is null)return Control(c,v,z);
  var w=(c.Width??0)*v.ScaleX;var h=(c.Height??0)*v.ScaleY;
  var relative=Pos(0,0,w,h)+Effects(c.Raw,v);
  var node=Control(c,v,z,relative);if(node is null)return null;
  var content=new Div{Key="content",Ref=BindTarget(guid,null,"Content",w,h,v),Style=Pos(0,0,w,h)+"overflow:hidden;will-change:transform,opacity;",Children=[node]};
  var children=new List<Node>();
  var parts=BehaviorRuntime.Parts(guid);
  foreach(var p in parts.Where(p=>p.Str("Layer")=="BelowContent"))children.Add(RenderPart(guid,p,w,h,v));
  children.Add(content);
  if(RenderIntrinsic(c,guid,w,h,v) is {} intrinsic)children.Add(intrinsic);
  foreach(var p in parts.Where(p=>p.Str("Layer")!="BelowContent"))children.Add(RenderPart(guid,p,w,h,v));
  return new Div{Key=c.Name,Ref=BindTarget(guid,null,"Control",w,h,v),Style=Pos(v.X(c.X),v.Y(c.Y),w,h)+F($"z-index:{z};")+"will-change:transform,opacity;",Children=[..children]};
 }
 Node RenderPart(string guid,JsonElement p,double w,double h,FrontedViewport v)
 {
  var name=p.Str("Name")??"";double partW=ParseValue(p.Str("WidthText"),p.Num("Width",w/v.ScaleX),w/v.ScaleX)*v.ScaleX;
  double partH=ParseValue(p.Str("HeightText"),p.Num("Height",h/v.ScaleY),h/v.ScaleY)*v.ScaleY;
  var visible=p.Str("Visibility") is null or "Visible";float opacity=(float)p.Num("Opacity",1);
  var style=Pos(p.Num("Left")*v.ScaleX,p.Num("Top")*v.ScaleY,partW,partH)+F($"z-index:{p.Num("ZIndex",10)};opacity:{(visible?opacity:0)};")+"pointer-events:none;will-change:opacity,transform;background-color:"+FrontedText.Color(p.Str("Fill"))+";";
  var effect=p.Get("Effect");if(effect.Str("Kind")=="Glow")style+=F($"box-shadow:0 0 {effect.Num("BlurRadius",30)*Math.Min(v.ScaleX,v.ScaleY)}px {FrontedText.Color(effect.Str("Color"),"#fff")};");
  Node[] children=Resources.Resolve(p.Str("ImagePath")) is {} path?[ImageNode(path,partW,partH,"Fill","width:100%;height:100%;","part-image",false)]:[];
  return new Div{Key="part-"+name,Ref=BindTarget(guid,name,"Control",partW,partH,v,opacity,visible),Style=style,Children=[..children]};
 }

 Node? RenderIntrinsic(FrontedControl c,string guid,double w,double h,FrontedViewport v)
 {
  var r=c.Raw;bool map=c.Type=="MapV2Display";
  if(!map&&!r.Flag("PickingBorderAvailable"))return null;
  var mapState=map?Bindings.ResolveMap(r.Str("MapKey")??""):null;
  var part=map?r.Items("InternalParts").FirstOrDefault(p=>(int)p.Num("Part",-1)==4):default;
  double px=map?part.Num("X")*v.ScaleX:0,py=map?part.Num("Y")*v.ScaleY:0;
  double pw=map?part.Num("Width",w/v.ScaleX)*v.ScaleX:w,ph=map?part.Num("Height",h/v.ScaleY)*v.ScaleY:h;
  var path=Resources.Resolve(r.Str("PickingBorderImagePath")??"Resources/pickingBorder.png");
  bool visible=mapState?.IsPicking==true;
  Node image=path!=null?ImageNode(path,pw,ph,r.Str("PickingBorderStretch")??"Fill","width:100%;height:100%;","picking-asset",false):
    new Div{Style=F($"width:100%;height:100%;border:3px solid {ResolveColor(r,"PickingBorderFillColor",fallback:"#67f788")};")};
  return new Div{Key="intrinsic-picking",Ref=BindTarget(guid,"PickingBorder","Control",pw,ph,v,1,visible),Style=Pos(px,py,pw,ph)+(visible?"opacity:1;":"opacity:0;")+"pointer-events:none;will-change:transform,opacity;",Children=[image]};
 }

}



