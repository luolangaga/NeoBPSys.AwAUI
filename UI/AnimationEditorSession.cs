using System.Globalization;
using System.Text.Json.Nodes;
using NeoBPSys.AwAUI.Frontend;
namespace NeoBPSys.AwAUI;
/// <summary>Independent transactional editor for one original V1 behavior and its real stages.</summary>
internal sealed class AnimationEditorSession : IDisposable {
 public sealed record Stage(string Graph,string Label);
 public sealed record Port(string Name,bool Value);
 public static readonly string[] Properties=["Opacity","Visibility","VisualOffsetX","VisualOffsetY","ClipInsetLeft","ClipInsetTop","ClipInsetRight","ClipInsetBottom","ScaleX","ScaleY","Rotation","Width","Height","FillColor","StrokeColor","StrokeThickness","TextColor","Foreground","FontSize","TintColor","TintStrength","TextureStrength","GaussianBlurRadius"];
 public static readonly string[] Easing=["Linear","SineInOut","CubicOut","CubicIn","CubicInOut","BackOut"];
 public static readonly string[] Catalog=["flow.start","flow.end","flow.delay","flow.parallel","flow.if","action.log","action.setProperty","action.resetProperty","action.animateProperty","value.number","value.eventContext","math.add","math.subtract","math.multiply","math.divide","math.modulo","math.negate","math.abs","math.min","math.max","math.clamp","math.round","math.floor","math.ceil"];
 public static string NodeLabel(string type)=>type switch{"flow.start"=>"开始","flow.end"=>"结束","flow.delay"=>"延迟","flow.parallel"=>"并行","flow.if"=>"条件分支","action.log"=>"日志","action.setProperty"=>"设置属性","action.resetProperty"=>"重置属性","action.animateProperty"=>"动画属性","value.number"=>"数字","value.eventContext"=>"事件上下文","math.add"=>"加法","math.subtract"=>"减法","math.multiply"=>"乘法","math.divide"=>"除法","math.modulo"=>"取余","math.negate"=>"取反","math.abs"=>"绝对值","math.min"=>"最小值","math.max"=>"最大值","math.clamp"=>"限制数值","math.round"=>"四舍五入","math.floor"=>"向下取整","math.ceil"=>"向上取整",_=>type};
 readonly FrontedBehaviorDocument parent;readonly int setIndex,behaviorIndex;string baseline;readonly string key;
 public FrontedBehaviorDocument Document{get;}
 public Stage[] Stages{get;}
 public string Kind{get;}
 public string Title{get;}
 public string Anchor{get;}
 public string BehaviorId{get;}
 public bool Dirty=>!JsonNode.DeepEquals(JsonNode.Parse(baseline),Document.Snapshot());
 public AnimationEditorSession(FrontedBehaviorDocument source,int set,int behavior,string windowKey){
  parent=source;setIndex=set;behaviorIndex=behavior;key=windowKey;baseline=source.Snapshot().ToJsonString();
  var path=Path.Combine(Path.GetTempPath(),"NeoAnimationEditor-"+Guid.NewGuid().ToString("N")+".json");
  try{source.SaveNew(path);Document=new(path,windowKey);}finally{if(File.Exists(path))File.Delete(path);}
  var info=SelectedBehavior;Kind=info["Kind"]?.ToString()??"OneShot";Title=info["Name"]?.ToString()??"Animation";
  BehaviorId=info["BehaviorId"]?.ToString()??throw new InvalidDataException("行为缺少稳定标识");
  Anchor=SelectedSet["BehaviorGuid"]?.ToString()??throw new InvalidDataException("控件缺少行为锚点");
  Stages=Kind switch{"Loop"=>[new("StartGraph","开始动画"),new("LoopGraph","循环动画"),new("StopGraph","停止动画")],"Transition"=>[new("ExitGraph","退场动画"),new("EnterGraph","入场动画")],_=>[new("Graph","动画")]};
 }
 JsonObject SelectedSet=>Set(Document.Snapshot());
 JsonObject SelectedBehavior=>Behavior(Document.Snapshot());
 JsonObject Set(JsonObject root)=>root["ControlBehaviorSets"]!.AsArray()[setIndex]!.AsObject();
 JsonObject Behavior(JsonObject root)=>Set(root)["Behaviors"]!.AsArray()[behaviorIndex]!.AsObject();
 static JsonObject EmptyGraph()=>new(){["Nodes"]=new JsonArray(),["Connections"]=new JsonArray()};
 JsonObject Graph(JsonObject root,string name){if(!Stages.Any(s=>s.Graph==name))throw new InvalidOperationException("Invalid animation stage");var b=Behavior(root);if(b[name] is not JsonObject g)b[name]=g=EmptyGraph();return g;}
 public JsonObject CurrentGraph(string name)=>Graph(Document.Snapshot(),name);
 public JsonObject CurrentBehavior=>SelectedBehavior;
 public JsonObject CurrentSet=>SelectedSet;
 public static string Id(JsonNode? node)=>node?["NodeId"]?.ToString()??"";
 public static double Num(JsonNode? n,double fallback=0)=>double.TryParse(n?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)?v:fallback;
 static JsonObject Props(string type)=>type switch{
 "flow.delay"=>new(){["DurationMs"]=300},"flow.parallel"=>new(){["BranchCount"]=3},"flow.if"=>new(){["Left"]="Event.Index",["Operator"]="Equals",["Right"]="0"},
 "action.log"=>new(){["Message"]=""},"action.setProperty"=>new(){["Target"]="Self",["TargetLayer"]="Auto",["PropertyName"]="Opacity",["Value"]="1",["ValueInputUnit"]="Absolute"},
 "action.resetProperty"=>new(){["Target"]="Self",["TargetLayer"]="Auto",["PropertyName"]="All"},
 "action.animateProperty"=>new(){["Target"]="Self",["TargetLayer"]="Auto",["PropertyName"]="Opacity",["From"]="0",["To"]="1",["DurationMs"]=300,["Easing"]="Linear",["WaitForCompletion"]=true,["FromInputUnit"]="Absolute",["ToInputUnit"]="Absolute"},
 "value.number"=>new(){["Value"]=0D},"value.eventContext"=>new(){["Path"]="Event.Index",["FallbackValue"]=0D},_=>new()};
 static JsonObject MakeNode(string type,double x,double y)=>new(){["NodeId"]=Guid.NewGuid().ToString("D"),["NodeType"]=type,["DisplayName"]=NodeLabel(type),["X"]=x,["Y"]=y,["Properties"]=Props(type)};
 static JsonObject Link(string source,string output,string target,string input)=>new(){["ConnectionId"]=Guid.NewGuid().ToString("D"),["SourceNodeId"]=source,["SourcePort"]=output,["TargetNodeId"]=target,["TargetPort"]=input};
 public static Port[] Inputs(JsonNode node){var type=node["NodeType"]?.ToString();return type switch{
 "flow.start" or "value.number" or "value.eventContext"=>[],
 "action.setProperty"=>[new("In",false),new("ValueInput",true)],"action.animateProperty"=>[new("In",false),new("FromInput",true),new("ToInput",true)],
 "math.clamp"=>[new("Value",true),new("Min",true),new("Max",true)],
 "math.negate" or "math.abs" or "math.round" or "math.floor" or "math.ceil"=>[new("Value",true)],
 _ when type?.StartsWith("math.")==true=>[new("Left",true),new("Right",true)],_=>[new("In",false)]};}
 public static Port[] Outputs(JsonNode node){var type=node["NodeType"]?.ToString();return type switch{"flow.end"=>[],"flow.if"=>[new("True",false),new("False",false)],"flow.parallel"=>Enumerable.Range(1,Math.Clamp((int)Num(node["Properties"]?["BranchCount"],3),1,20)).Select(i=>new Port("Branch"+i,false)).Append(new("Out",false)).ToArray(),_ when type?.StartsWith("math.")==true||type?.StartsWith("value.")==true=>[new("Value",true)],_=>[new("Out",false)]};}
 public string Add(string stage,string type,double x,double y){if(!Catalog.Contains(type))throw new ArgumentException("未知节点");var node=MakeNode(type,x,y);Document.Apply(root=>{var items=Graph(root,stage)["Nodes"]!.AsArray();if(type is "flow.start" or "flow.end"&&items.Any(n=>n?["NodeType"]?.ToString()==type))throw new InvalidOperationException("图只能有一个开始和结束");items.Add((JsonNode)node);});return Id(node);}
 public string Duplicate(string stage,string id){string result="";Document.Apply(root=>{var list=Graph(root,stage)["Nodes"]!.AsArray();var original=list.First(n=>Id(n)==id)!;if(original["NodeType"]?.ToString() is "flow.start" or "flow.end")throw new InvalidOperationException("不能复制开始/结束节点");var copy=original.DeepClone().AsObject();result=Guid.NewGuid().ToString("D");copy["NodeId"]=result;copy["X"]=Num(copy["X"])+24;copy["Y"]=Num(copy["Y"])+24;list.Add((JsonNode)copy);});return result;}
 public void StartEnd(string stage){Document.Apply(root=>{var g=Graph(root,stage);var nodes=g["Nodes"]!.AsArray();var edges=g["Connections"]!.AsArray();var start=nodes.FirstOrDefault(n=>n?["NodeType"]?.ToString()=="flow.start");var end=nodes.FirstOrDefault(n=>n?["NodeType"]?.ToString()=="flow.end");if(start is null){start=MakeNode("flow.start",40,100);nodes.Add(start);}if(end is null){end=MakeNode("flow.end",500,100);nodes.Add(end);}if(nodes.Count==2&&edges.Count==0)edges.Add((JsonNode)Link(Id(start),"Out",Id(end),"In"));});}
 public void Remove(string stage,string id){Document.Apply(root=>{var g=Graph(root,stage);var nodes=g["Nodes"]!.AsArray();var target=nodes.First(n=>Id(n)==id);nodes.Remove(target);var edges=g["Connections"]!.AsArray();foreach(var edge in edges.Where(n=>n?["SourceNodeId"]?.ToString()==id||n?["TargetNodeId"]?.ToString()==id).ToArray())edges.Remove(edge);});}
 public void Move(string stage,string id,double x,double y){Document.Apply(root=>{var node=Graph(root,stage)["Nodes"]!.AsArray().First(n=>Id(n)==id)!;node["X"]=Math.Clamp(x,-100000,100000);node["Y"]=Math.Clamp(y,-100000,100000);});}
 public void SetProperty(string stage,string id,string property,JsonNode? value){Document.Apply(root=>{var node=Graph(root,stage)["Nodes"]!.AsArray().First(n=>Id(n)==id)!;if(node["Properties"] is not JsonObject props)node["Properties"]=props=new JsonObject();props[property]=value?.DeepClone();if(property=="BranchCount"){var edges=Graph(root,stage)["Connections"]!.AsArray();var valid=Outputs(node).Select(p=>p.Name).ToHashSet();foreach(var edge in edges.Where(e=>e?["SourceNodeId"]?.ToString()==id&&!valid.Contains(e?["SourcePort"]?.ToString()??"")).ToArray())edges.Remove(edge);}});}
 public void Connect(string stage,string from,string output,string to,string input){Document.Apply(root=>{if(from==to)throw new InvalidOperationException("不能连接同一节点");var graph=Graph(root,stage);var nodes=graph["Nodes"]!.AsArray();var a=nodes.First(n=>Id(n)==from)!;var b=nodes.First(n=>Id(n)==to)!;var o=Outputs(a).FirstOrDefault(p=>p.Name==output)??throw new InvalidDataException("输出端口不存在");var i=Inputs(b).FirstOrDefault(p=>p.Name==input)??throw new InvalidDataException("输入端口不存在");if(o.Value!=i.Value)throw new InvalidDataException("流程端与数值端不能连接");var edges=graph["Connections"]!.AsArray();foreach(var e in edges.Where(e=>o.Value?e?["TargetNodeId"]?.ToString()==to&&e?["TargetPort"]?.ToString()==input:e?["SourceNodeId"]?.ToString()==from&&e?["SourcePort"]?.ToString()==output).ToArray())edges.Remove(e);edges.Add((JsonNode)Link(from,output,to,input));});}
 public void Disconnect(string stage,string connection){Document.Apply(root=>{var edges=Graph(root,stage)["Connections"]!.AsArray();var e=edges.FirstOrDefault(n=>n?["ConnectionId"]?.ToString()==connection);if(e!=null)edges.Remove(e);});}
 public string[] Validate(string stage){var graph=CurrentGraph(stage);var nodes=graph["Nodes"]!.AsArray();var edges=graph["Connections"]!.AsArray();if(nodes.Count==0)return [];var errors=new List<string>();var index=nodes.ToDictionary(Id,n=>n!);var flow=nodes.Where(n=>!((n?["NodeType"]?.ToString()??"").StartsWith("value.")||(n?["NodeType"]?.ToString()??"").StartsWith("math."))).ToArray();var starts=flow.Where(n=>n?["NodeType"]?.ToString()=="flow.start").ToArray();var ends=flow.Where(n=>n?["NodeType"]?.ToString()=="flow.end").ToArray();if(starts.Length!=1||ends.Length!=1)errors.Add("非空图需一个开始和一个结束节点");
 foreach(var e in edges){string a=e?["SourceNodeId"]?.ToString()??"",b=e?["TargetNodeId"]?.ToString()??"",o=e?["SourcePort"]?.ToString()??"",i=e?["TargetPort"]?.ToString()??"";if(!index.TryGetValue(a,out var x)||!index.TryGetValue(b,out var y)){errors.Add("连接端点缺失");continue;}var op=Outputs(x).FirstOrDefault(p=>p.Name==o);var ip=Inputs(y).FirstOrDefault(p=>p.Name==i);if(op==null||ip==null||op.Value!=ip.Value)errors.Add("无效连接端口");}
 if(starts.Length==1){var seen=new HashSet<string>();var active=new HashSet<string>();bool cycle=false;void Walk(string a){if(!active.Add(a)){cycle=true;return;}if(seen.Add(a))foreach(var e in edges.Where(e=>e?["SourceNodeId"]?.ToString()==a))Walk(e?["TargetNodeId"]?.ToString()??"");active.Remove(a);}Walk(Id(starts[0]));if(cycle)errors.Add("流程图存在循环连接");if(flow.Any(n=>!seen.Contains(Id(n))))errors.Add("存在不可达流程节点");}
 return errors.Distinct().ToArray();}
 public void Save(string path,Action<string> persisted){if(!JsonNode.DeepEquals(JsonNode.Parse(baseline),parent.Snapshot()))throw new InvalidOperationException("上一级行为编辑器中的文档已变化，请重新打开");foreach(var stage in Stages){var errors=Validate(stage.Graph);if(errors.Length>0)throw new InvalidDataException(stage.Label+"："+string.Join("；",errors));}Document.SaveNew(path);persisted(path);parent.Replace(Document.Snapshot().ToJsonString());baseline=parent.Snapshot().ToJsonString();}
 public JsonObject PreviewDocument(string prefix){
  var root=Document.Snapshot();var set=Set(root);var selected=Behavior(root).DeepClone().AsObject();foreach(var item in root["ControlBehaviorSets"]!.AsArray())if(item is JsonObject objectSet)objectSet["Behaviors"]=new JsonArray();
  var list=set["Behaviors"]!.AsArray();
  foreach(var stage in Stages){var graph=selected[stage.Graph] as JsonObject??EmptyGraph();if(graph["Nodes"]!.AsArray().Count==0)continue;list.Add((JsonNode)new JsonObject{["BehaviorId"]=Guid.NewGuid().ToString("D"),["Name"]=stage.Label,["Enabled"]=true,["Kind"]="OneShot",["Trigger"]=new JsonObject{["EventType"]=prefix+"."+stage.Graph},["Graph"]=graph.DeepClone(),["ReentryPolicy"]="InterruptPrevious"});}
  if(Kind=="Loop"){var loop=selected.DeepClone().AsObject();loop["BehaviorId"]=Guid.NewGuid().ToString("D");loop["Enabled"]=true;loop["StartTrigger"]=new JsonObject{["EventType"]=prefix+".LoopStart"};loop["StopTriggers"]=new JsonArray(new JsonObject{["EventType"]=prefix+".LoopStop"});list.Add((JsonNode)loop);}
  var targets=new HashSet<string>(StringComparer.Ordinal){"Self"};foreach(var stage in Stages)if(selected[stage.Graph]?["Nodes"] is JsonArray nodes)foreach(var n in nodes){var t=n?["Properties"]?["Target"]?.ToString();if(t is not null)targets.Add(t);}
  foreach(var target in targets){var start=MakeNode("flow.start",0,0);var c1=MakeNode("action.resetProperty",1,0);var c2=MakeNode("action.resetProperty",2,0);var end=MakeNode("flow.end",3,0);c1["Properties"]!["Target"]=target;c1["Properties"]!["TargetLayer"]="Control";c1["Properties"]!["PropertyName"]="All";c2["Properties"]!["Target"]=target;c2["Properties"]!["TargetLayer"]="Content";c2["Properties"]!["PropertyName"]="All";list.Add((JsonNode)new JsonObject{["BehaviorId"]=Guid.NewGuid().ToString("D"),["Name"]="Reset target",["Enabled"]=true,["Kind"]="OneShot",["Trigger"]=new JsonObject{["EventType"]=prefix+".Reset."+target},["Graph"]=new JsonObject{["Nodes"]=new JsonArray(start,c1,c2,end),["Connections"]=new JsonArray(Link(Id(start),"Out",Id(c1),"In"),Link(Id(c1),"Out",Id(c2),"In"),Link(Id(c2),"Out",Id(end),"In"))}});}
  return root;
 }
 public void Dispose(){}
}

