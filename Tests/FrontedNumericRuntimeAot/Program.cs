using NeoBPSys.AwAUI.Frontend;
using System.Text.Json.Nodes;
using System.Globalization;
using System.Diagnostics;
static JsonObject Node(string id,string type,JsonObject? properties=null)=>new(){["NodeId"]=id,["NodeType"]=type,["Properties"]=properties??new JsonObject()};
static JsonObject Link(string a,string o,string b,string i)=>new(){["SourceNodeId"]=a,["SourcePort"]=o,["TargetNodeId"]=b,["TargetPort"]=i};
static JsonObject Constant(string id,double v)=>Node(id,"value.number",new(){["Value"]=v});
static FrontedBehaviorRuntime Runtime(JsonArray nodes,JsonArray edges){var doc=new JsonObject{["ControlBehaviorSets"]=new JsonArray(new JsonObject{["BehaviorGuid"]="fixture",["DisplayName"]="Fixture",["Behaviors"]=new JsonArray(new JsonObject{["Kind"]="OneShot",["BehaviorId"]="fixture",["Trigger"]=new JsonObject{["EventType"]="fixture.event"},["Graph"]=new JsonObject{["Nodes"]=nodes,["Connections"]=edges}})})};string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");File.WriteAllText(path,doc.ToJsonString());try{return FrontedBehaviorRuntime.Load(path);}finally{File.Delete(path);}}
static void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);}
static (JsonArray Nodes,JsonArray Edges) Standard(string property="Width",string unit="Absolute",string value="45"){
 return (new JsonArray(Node("start","flow.start"),Node("set","action.setProperty",new(){["Target"]="Self",["PropertyName"]=property,["Value"]=value,["ValueInputUnit"]=unit}),Node("log","action.log",new(){["Message"]="actual original log"}),Node("end","flow.end")),new JsonArray(Link("start","Out","set","In"),Link("set","Out","log","In"),Link("log","Out","end","In")));
}
var cases=new (string Type,double A,double B,double C,double Expected)[]{("math.add",6,3,0,9),("math.subtract",6,3,0,3),("math.multiply",6,3,0,18),("math.divide",6,3,0,2),("math.modulo",7,3,0,1),("math.negate",5,0,0,-5),("math.abs",-2,0,0,2),("math.min",8,3,0,3),("math.max",8,3,0,8),("math.clamp",12,1,8,8),("math.round",2.5,0,0,2),("math.floor",3.9,0,0,3),("math.ceil",3.1,0,0,4)};
foreach(var c in cases){var (n,e)=Standard();n.Add((JsonNode)Node("math",c.Type));n.Add((JsonNode)Constant("a",c.A));n.Add((JsonNode)Constant("b",c.B));n.Add((JsonNode)Constant("c",c.C));if(c.Type=="math.clamp"){e.Add((JsonNode)Link("a","Value","math","Value"));e.Add((JsonNode)Link("b","Value","math","Min"));e.Add((JsonNode)Link("c","Value","math","Max"));}else if(c.Type is "math.negate" or "math.abs" or "math.round" or "math.floor" or "math.ceil"){e.Add((JsonNode)Link("a","Value","math","Value"));}else{e.Add((JsonNode)Link("a","Value","math","Left"));e.Add((JsonNode)Link("b","Value","math","Right"));}e.Add((JsonNode)Link("math","Value","set","ValueInput"));using var rt=Runtime(n,e);string log="";rt.Diagnostic=x=>log=x;rt.Dispatch("fixture.event",new Dictionary<string,object?>());Check(double.Parse(rt.Visual("fixture")["Width"],CultureInfo.InvariantCulture)==c.Expected,c.Type+" original output");Check(log=="actual original log",c.Type+" flow continued");}
{
var(n,e)=Standard("VisualOffsetX","Percent");n.Add((JsonNode)Node("ctx","value.eventContext",new(){["Path"]="Event.amount",["FallbackValue"]=23}));e.Add((JsonNode)Link("ctx","Value","set","ValueInput"));using var rt=Runtime(n,e);rt.Dispatch("fixture.event",new Dictionary<string,object?>{["amount"]=42});Check(rt.Visual("fixture")["VisualOffsetX"]=="42%","connected event value percent");rt.Dispatch("fixture.event",new Dictionary<string,object?>());Check(rt.Visual("fixture")["VisualOffsetX"]=="23%","event fallback");
}{
var(n,e)=Standard(value:"=Event.amount * (2 + 3)");using var rt=Runtime(n,e);rt.Dispatch("fixture.event",new Dictionary<string,object?>{["amount"]=4});Check(rt.Visual("fixture")["Width"]=="20","original expression parser");
}{
var(n,e)=Standard("Opacity","Percent");n.Add((JsonNode)Constant("a",42));e.Add((JsonNode)Link("a","Value","set","ValueInput"));using var rt=Runtime(n,e);rt.Dispatch("fixture.event",new Dictionary<string,object?>());Check(!rt.Visual("fixture").ContainsKey("Opacity"),"reject relative percentage on opacity");
}{
var(n,e)=Standard("Width");n.Add((JsonNode)Node("a","math.negate"));e.Add((JsonNode)Link("a","Value","a","Value"));e.Add((JsonNode)Link("a","Value","set","ValueInput"));using var rt=Runtime(n,e);rt.Dispatch("fixture.event",new Dictionary<string,object?>());Check(!rt.Visual("fixture").ContainsKey("Width"),"reject graph cycle");
}{
var(n,e)=Standard("Width");n.Add((JsonNode)Node("a","math.divide"));n.Add((JsonNode)Constant("b",1));n.Add((JsonNode)Constant("c",0));e.Add((JsonNode)Link("b","Value","a","Left"));e.Add((JsonNode)Link("c","Value","a","Right"));e.Add((JsonNode)Link("a","Value","set","ValueInput"));using var rt=Runtime(n,e);rt.Dispatch("fixture.event",new Dictionary<string,object?>());Check(!rt.Visual("fixture").ContainsKey("Width"),"reject divide by zero");
}
foreach(var (e,v) in new[]{("Linear",.25),("SineInOut",.1464466094067262),("CubicOut",.578125),("CubicIn",.015625),("CubicInOut",.0625),("BackOut",1.1084550858899107)})Check(Math.Abs(FrontedBehaviorRuntime.InterpolateProgress(e,.25)-v)<1e-8,e+" interpolation exact");
{
var(n,e)=Standard();n[1]=Node("set","action.animateProperty",new(){["PropertyName"]="Opacity",["From"]="0",["To"]="1",["DurationMs"]=200,["WaitForCompletion"]=false,["Easing"]="CubicOut"});using var rt=Runtime(n,e);string log="";rt.Diagnostic=x=>log=x;rt.Dispatch("fixture.event",new Dictionary<string,object?>());Check(log=="actual original log","nonwaiting animate continues flow before finishing");await Task.Delay(300);Check(rt.Visual("fixture")["Opacity"]=="1","nonwaiting animation reaches endpoint");
}

{
var loopDoc=new JsonObject{["ControlBehaviorSets"]=new JsonArray(new JsonObject{["BehaviorGuid"]="loop",["Behaviors"]=new JsonArray(new JsonObject{["Kind"]="Loop",["BehaviorId"]="loop",["StartTrigger"]=new JsonObject{["EventType"]="start"},["StopTriggers"]=new JsonArray(new JsonObject{["EventType"]="stop"}),["LoopPolicy"]=new JsonObject{["RepeatCount"]=-1,["IntervalMs"]=20,["StopMode"]="RunStopGraph"},["StartGraph"]=EventGraph("Width","=StartEvent.amount"),["LoopGraph"]=EventGraph("Height","=StartEvent.amount * 2"),["StopGraph"]=EventGraph("Opacity","=StopEvent.amount + StartEvent.amount")})})};
static JsonObject EventGraph(string property,string value)=>new(){["Nodes"]=new JsonArray(Node("start","flow.start"),Node("set","action.setProperty",new(){["PropertyName"]=property,["Value"]=value}),Node("end","flow.end")),["Connections"]=new JsonArray(Link("start","Out","set","In"),Link("set","Out","end","In"))};
var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");File.WriteAllText(temp,loopDoc.ToJsonString());using var rt=FrontedBehaviorRuntime.Load(temp);File.Delete(temp);rt.Dispatch("start",new Dictionary<string,object?>{["amount"]=.2});await Task.Delay(100);Check(double.Parse(rt.Visual("loop")["Width"],CultureInfo.InvariantCulture)==.2,"loop start event preserved");Check(double.Parse(rt.Visual("loop")["Height"],CultureInfo.InvariantCulture)==.4,"loop repeated stage has start event context");rt.Dispatch("stop",new Dictionary<string,object?>{["amount"]=.3});await Task.Delay(100);Check(double.Parse(rt.Visual("loop")["Opacity"],CultureInfo.InvariantCulture)==.5,"loop stop resolves both trigger payloads");
}
{
var(n,e)=Standard();n[1]=Node("set","action.animateProperty",new(){["PropertyName"]="Opacity",["From"]="0",["To"]="1",["DurationMs"]=500,["WaitForCompletion"]=true,["Easing"]="Linear"});using var rt=Runtime(n,e);rt.Dispatch("fixture.event",new Dictionary<string,object?>());await Task.Delay(100);rt.CancelActiveAnimations();var val=rt.Visual("fixture")["Opacity"];await Task.Delay(500);Check(val==rt.Visual("fixture")["Opacity"]&&val!="1","preview cancellation retains intermediate state");
}

Console.WriteLine("FINISHED");



