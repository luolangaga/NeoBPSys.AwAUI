using System.Text.Json;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI.Frontend;
// Editable native copy of V1 behavior source, preserving graph metadata, layout and unknown extensions.
public sealed class FrontedBehaviorDocument
{
 JsonObject data;readonly Stack<string> undo=new(),redo=new();
 public FrontedBehaviorDocument(string? path,string window){
  data=path is not null&&File.Exists(path)?JsonNode.Parse(File.ReadAllText(path))?.AsObject()??throw new InvalidDataException("Missing behavior source"):
   new JsonObject{["Version"]=1,["WindowType"]=window,["CanvasName"]="BaseCanvas",["ControlBehaviorSets"]=new JsonArray()};
  Validate();
 }
 JsonArray Sets=>data["ControlBehaviorSets"]!.AsArray();
 public JsonObject Snapshot()=>data.DeepClone().AsObject();
 public void Apply(Action<JsonObject> change){var old=data.ToJsonString();try{change(data);Validate();}catch{data=JsonNode.Parse(old)!.AsObject();throw;}undo.Push(old);redo.Clear();}
 public void Undo(){if(undo.TryPop(out var old)){redo.Push(data.ToJsonString());data=JsonNode.Parse(old)!.AsObject();}}
 public void Redo(){if(redo.TryPop(out var next)){undo.Push(data.ToJsonString());data=JsonNode.Parse(next)!.AsObject();}}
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
}

