using System.Text.Json;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI.Frontend;
// Editable native copy of V1 behavior source, preserving graph metadata, layout and unknown extensions.
public sealed class FrontedBehaviorDocument
{
 JsonObject data;readonly Stack<string> undo=new(),redo=new();
 public event Action? Changed;
 public FrontedBehaviorDocument(string? path,string window){
  data=path is not null&&File.Exists(path)?JsonNode.Parse(File.ReadAllText(path))?.AsObject()??throw new InvalidDataException("Missing behavior source"):
   new JsonObject{["Version"]=1,["WindowType"]=window,["CanvasName"]="BaseCanvas",["ControlBehaviorSets"]=new JsonArray()};
  Validate();
 }
 JsonArray Sets=>data["ControlBehaviorSets"]!.AsArray();
 public JsonObject Snapshot()=>data.DeepClone().AsObject();
 public void Apply(Action<JsonObject> change){var old=data.ToJsonString();try{change(data);Validate();}catch{data=JsonNode.Parse(old)!.AsObject();throw;}undo.Push(old);redo.Clear();Changed?.Invoke();}
 public void Undo(){if(undo.TryPop(out var old)){redo.Push(data.ToJsonString());data=JsonNode.Parse(old)!.AsObject();Changed?.Invoke();}}
 public void Redo(){if(redo.TryPop(out var next)){undo.Push(data.ToJsonString());data=JsonNode.Parse(next)!.AsObject();Changed?.Invoke();}}
 public void SetEnabled(int set,int behavior,bool enabled)=>Apply(d=>Sets[set]!.AsObject()["Behaviors"]!.AsArray()[behavior]!.AsObject()["Enabled"]=enabled);
 public void SetNodeProperty(int set,int behavior,string graph,int node,string prop,JsonNode? value)=>Apply(d=>{
  var obj=Sets[set]!["Behaviors"]![behavior]![graph]!["Nodes"]![node]!.AsObject();if(obj["Properties"] is not JsonObject props)obj["Properties"]=props=new JsonObject();props[prop]=value?.DeepClone();
 });
 public void MoveNode(int set,int behavior,string graph,int node,double x,double y)=>Apply(d=>{var item=Sets[set]!["Behaviors"]![behavior]![graph]!["Nodes"]![node]!.AsObject();item["X"]=x;item["Y"]=y;});
 public void Replace(string json)=>Apply(d=>{data=JsonNode.Parse(json)?.AsObject()??throw new InvalidDataException("A behavior document needs a JSON object.");});
 public void SaveNew(string path){using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var w=new StreamWriter(file);w.Write(data.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));}
 void Validate(){
  if(data["Version"]?.GetValue<int>()!=1||data["ControlBehaviorSets"] is not JsonArray sets||sets.Count>4096)throw new InvalidDataException("Invalid V1 behavior document.");
  foreach(var set in sets){if(set?["BehaviorGuid"] is not JsonValue g||!Guid.TryParse(g.ToString(),out _))throw new InvalidDataException("Invalid behavior GUID.");if(set["Behaviors"] is not JsonArray behaviors||behaviors.Count>1024)throw new InvalidDataException("Invalid behaviors array.");
   foreach(var item in behaviors){foreach(var name in new[]{"Graph","StartGraph","LoopGraph","StopGraph","ExitGraph","EnterGraph"}){if(item?[name] is not JsonObject graph)continue;var nodes=graph["Nodes"] as JsonArray;var edges=graph["Connections"] as JsonArray;if(nodes is null||edges is null||nodes.Count>4096||edges.Count>8192)throw new InvalidDataException("Invalid graph size.");var ids=new HashSet<string>(StringComparer.Ordinal);foreach(var n in nodes){var id=n?["NodeId"]?.ToString();if(string.IsNullOrWhiteSpace(id)||!ids.Add(id))throw new InvalidDataException("Missing or duplicate graph node ID.");}}}
  }
 }

 JsonObject Graph(int set,int behavior,string name)
 {
  if(name is not ("Graph" or "StartGraph" or "LoopGraph" or "StopGraph" or "ExitGraph" or "EnterGraph"))throw new ArgumentException("Invalid graph");
  var item=Sets[set]!["Behaviors"]![behavior]!.AsObject();
  if(item[name] is not JsonObject graph)item[name]=graph=new JsonObject{["Nodes"]=new JsonArray(),["Connections"]=new JsonArray()};
  return graph;
 }
 public void AddNode(int set,int behavior,string graph,string type,double x,double y)=>Apply(_=>{
  if(type is not ("flow.start" or "flow.end" or "flow.if" or "flow.parallel" or "flow.delay" or "action.setProperty" or "action.resetProperty" or "action.animateProperty"))throw new InvalidDataException("Unsupported original graph node type");
  var g=Graph(set,behavior,graph);var nodes=g["Nodes"]!.AsArray();
  if(type=="flow.start"&&nodes.Any(n=>n?["NodeType"]?.ToString()==type))throw new InvalidOperationException("Graph already has a start node");
  var props=new JsonObject();
  if(type.StartsWith("action.")){props["Target"]="Self";props["TargetLayer"]="Control";props["PropertyName"]="Opacity";}
  if(type=="action.animateProperty"){props["From"]="0";props["To"]="1";props["DurationMs"]=300;props["Easing"]="EaseOut";props["WaitForCompletion"]=true;}
  if(type=="action.setProperty")props["Value"]="1";
  nodes.Add((JsonNode)new JsonObject{["NodeId"]=Guid.NewGuid().ToString(),["NodeType"]=type,["DisplayName"]=type,["X"]=x,["Y"]=y,["Properties"]=props});
 });
 public void RemoveNode(int set,int behavior,string graph,int node)=>Apply(_=>{
  var g=Graph(set,behavior,graph);var nodes=g["Nodes"]!.AsArray();string id=nodes[node]?["NodeId"]?.ToString()??throw new InvalidDataException("Missing node");nodes.RemoveAt(node);
  var connections=g["Connections"]!.AsArray();foreach(var edge in connections.Where(n=>n?["SourceNodeId"]?.ToString()==id||n?["TargetNodeId"]?.ToString()==id).ToArray())connections.Remove(edge);
 });
 public void Connect(int set,int behavior,string graph,string source,string sourcePort,string target,string targetPort)=>Apply(_=>{
  var g=Graph(set,behavior,graph);var nodes=g["Nodes"]!.AsArray();
  if(source==target||!nodes.Any(n=>n?["NodeId"]?.ToString()==source)||!nodes.Any(n=>n?["NodeId"]?.ToString()==target))throw new InvalidOperationException("Invalid endpoints");
  if(string.IsNullOrWhiteSpace(sourcePort)||string.IsNullOrWhiteSpace(targetPort))throw new InvalidOperationException("Port required");
  var edges=g["Connections"]!.AsArray();
  if(edges.Any(e=>e?["SourceNodeId"]?.ToString()==source&&e?["SourcePort"]?.ToString()==sourcePort))throw new InvalidOperationException("Source port already has an outgoing connection");
  edges.Add((JsonNode)new JsonObject{["ConnectionId"]=Guid.NewGuid().ToString(),["SourceNodeId"]=source,["SourcePort"]=sourcePort,["TargetNodeId"]=target,["TargetPort"]=targetPort});
 });
 public void Disconnect(int set,int behavior,string graph,int index)=>Apply(_=>Graph(set,behavior,graph)["Connections"]!.AsArray().RemoveAt(index));
 public void AddBehavior(string guid,string name,string behaviorName,string kind,string eventType)=>Apply(document=>{
  if(!Guid.TryParse(guid,out _)||string.IsNullOrWhiteSpace(behaviorName)||string.IsNullOrWhiteSpace(eventType)||kind is not ("OneShot" or "Loop" or "Transition"))throw new InvalidDataException("Invalid behavior");
  var set=Sets.FirstOrDefault(s=>s?["BehaviorGuid"]?.ToString()==guid) as JsonObject;
  if(set is null){set=new JsonObject{["BehaviorGuid"]=guid,["DisplayName"]=name,["AnimationParts"]=new JsonArray(),["Behaviors"]=new JsonArray()};Sets.Add((JsonNode)set);}
  var b=new JsonObject{["BehaviorId"]=Guid.NewGuid().ToString(),["Name"]=behaviorName,["Kind"]=kind,["Enabled"]=true};
  var trigger=new JsonObject{["EventType"]=eventType,["Source"]=null,["Filters"]=new JsonArray()};
  b[kind=="Loop"?"StartTrigger":kind=="Transition"?"TransitionTrigger":"Trigger"]=trigger;
  foreach(var g in new[]{"Graph","StartGraph","LoopGraph","StopGraph","ExitGraph","EnterGraph"})b[g]=new JsonObject{["Nodes"]=new JsonArray(),["Connections"]=new JsonArray()};
  if(kind=="Loop")b["StopTriggers"]=new JsonArray();set["Behaviors"]!.AsArray().Add((JsonNode)b);
 });
 public void SetTrigger(int set,int behavior,string triggerName,JsonNode? value)=>Apply(_=>{
  if(triggerName is not ("Trigger" or "StartTrigger" or "StopTriggers" or "TransitionTrigger"))throw new ArgumentException("Invalid trigger");
  Sets[set]!["Behaviors"]![behavior]![triggerName]=value?.DeepClone();
 });

}

