using System.Globalization;
using System.Text.Json;

namespace NeoBPSys.AwAUI.Frontend;
// Ported from original FrontedNumericGraphValueResolver under GPL-3.0.
public sealed partial class FrontedBehaviorRuntime {
 static readonly HashSet<string> NumericProperties=new("Opacity,VisualOffsetX,VisualOffsetY,ClipInsetLeft,ClipInsetTop,ClipInsetRight,ClipInsetBottom,ScaleX,ScaleY,Rotation,Width,Height,StrokeThickness,FontSize,TintStrength,TextureStrength,GaussianBlurRadius,DurationMs".Split(','),StringComparer.OrdinalIgnoreCase);
 static readonly HashSet<string> PercentProperties=new("VisualOffsetX,VisualOffsetY,ClipInsetLeft,ClipInsetTop,ClipInsetRight,ClipInsetBottom".Split(','),StringComparer.OrdinalIgnoreCase);
 sealed class NumericResolver(Dictionary<string,JsonElement> nodes,JsonElement[] edges,Context ctx){
 readonly HashSet<string> resolving=new(StringComparer.Ordinal);
 (bool Found,double Value) Payload(string path){
 var raw=Resolve(path.Contains('.')?path:"Event."+path,ctx);return raw!=null&&double.TryParse(Text(raw),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)?(true,v):(false,0);
 }
 JsonElement Incoming(string id,string port)=>edges.FirstOrDefault(e=>Str(e,"TargetNodeId")==id&&Str(e,"TargetPort")==port);
 double Number(JsonElement p,string key){if(double.TryParse(Str(p,key),NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n))return n;throw new InvalidDataException("Numeric constant is invalid.");}
 double Eval(string id){
 if(resolving.Count>=256||!resolving.Add(id))throw new InvalidDataException("Numeric graph contains a cycle or exceeds depth limit.");
 try{if(!nodes.TryGetValue(id,out var node))throw new InvalidDataException("Numeric value source node is missing.");var props=Prop(node,"Properties");
 double Input(string port){var e=Incoming(id,port);if(e.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Numeric input '"+port+"' is not connected.");return Eval(Str(e,"SourceNodeId"));}
 var val=Str(node,"NodeType") switch{
 "value.number"=>Number(props,"Value"),"value.eventContext"=>Payload(Str(props,"Path")) is var found&&found.Found?found.Value:Number(props,"FallbackValue"),
 "math.negate"=>-Input("Value"),"math.abs"=>Math.Abs(Input("Value")),"math.round"=>Math.Round(Input("Value")),"math.floor"=>Math.Floor(Input("Value")),"math.ceil"=>Math.Ceiling(Input("Value")),
 "math.add"=>Input("Left")+Input("Right"),"math.subtract"=>Input("Left")-Input("Right"),"math.multiply"=>Input("Left")*Input("Right"),"math.divide"=>Input("Left")/Input("Right"),"math.modulo"=>Input("Left")%Input("Right"),"math.min"=>Math.Min(Input("Left"),Input("Right")),"math.max"=>Math.Max(Input("Left"),Input("Right")),"math.clamp"=>Math.Clamp(Input("Value"),Input("Min"),Input("Max")),
 _=>throw new InvalidDataException("Node does not produce a numeric value.")};
 if(!double.IsFinite(val))throw new InvalidDataException("Numeric result must be finite.");return val;
 }finally{resolving.Remove(id);}
 }
 public string ResolveAction(JsonElement node,string name,string fallback=""){
 var id=Str(node,"NodeId");var p=Prop(node,"Properties");var raw=Str(p,name,fallback);var edge=Incoming(id,name+"Input");bool connected=edge.ValueKind==JsonValueKind.Object;
 if(connected){
 var property=Str(p,"PropertyName");if(!NumericProperties.Contains(property))throw new InvalidDataException("Connected numeric input requires a numeric target property.");string unit=Str(p,name+"InputUnit");if(!unit.Equals("Absolute",StringComparison.OrdinalIgnoreCase)&&!unit.Equals("Percent",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Connected numeric input requires an explicit unit.");
 if(unit.Equals("Percent",StringComparison.OrdinalIgnoreCase)&&!PercentProperties.Contains(property))throw new InvalidDataException("Percent requires relative length property.");
 return Eval(Str(edge,"SourceNodeId")).ToString("G17",CultureInfo.InvariantCulture)+(unit.Equals("Percent",StringComparison.OrdinalIgnoreCase)?"%":"");
 }
 if(raw.TrimStart().StartsWith('=')){if(!FrontedNumericExpressionEvaluator.TryEvaluate(raw,Payload,out var result,out var error))throw new InvalidDataException(error);return result.ToString("G17",CultureInfo.InvariantCulture);}
 return raw;
 }
 }
 public static double InterpolateProgress(string easing,double x){
 x=Math.Clamp(x,0,1);return easing switch{
 "SineInOut"=>(1-Math.Cos(Math.PI*x))/2,"CubicOut"=>1-Math.Pow(1-x,3),"CubicIn"=>x*x*x,"CubicInOut"=>x<.5?4*x*x*x:1-Math.Pow(-2*x+2,3)/2,"BackOut"=>1-Math.Pow(1-x,3)+(1-x)*Math.Sin(Math.PI*(1-x)),
 "EaseIn"=>x*x,"EaseOut"=>1-(1-x)*(1-x),"EaseInOut"=>x<.5?2*x*x:1-Math.Pow(-2*x+2,2)/2,_=>x};
 }
}



