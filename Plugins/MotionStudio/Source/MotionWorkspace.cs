using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;
using neo_bpsys_wpf.MotionStudio.Models;
namespace neo_bpsys_wpf.MotionStudio.Services;
public sealed record MotionTarget(string Key,string DisplayName,string ControlType,Guid BehaviorGuid,string? PartName=null){
 public string Target=>PartName is null?"Self":$"part:{BehaviorGuid:D}:{PartName}";
}
public sealed record MotionEdit(string LayoutJson,string BehaviorJson,Guid BehaviorGuid,Guid BehaviorId,bool AssignedAnchor,MotionParameters Parameters,string Preset,string EventType);
public sealed record MotionBackup(string Directory,DateTimeOffset Time,string Window);
public sealed class MotionWorkspace {
 readonly MotionGraphBuilder builder=new();
 public IReadOnlyList<PresetItem> Presets=>MotionGraphBuilder.Presets;
 static readonly JsonSerializerOptions JsonOptions=new(){WriteIndented=true};
 static JsonObject Parse(string source)=>JsonNode.Parse(source,new JsonNodeOptions(),new JsonDocumentOptions{MaxDepth=96}) as JsonObject??throw new InvalidDataException("Malformed object");
 static JsonObject Controls(JsonObject layout,bool bo3)=>bo3&&layout["CanvasSettings"]?["EnableBoModeStates"]?.GetValue<bool>()==true&&layout["CanvasSettings"]?["BoModeStates"]?["Bo3"] is JsonObject alt?alt["Controls"]!.AsObject():layout["ControlLayout"]!["Controls"]!.AsObject();
 static JsonArray Sets(JsonObject behavior)=>behavior["ControlBehaviorSets"] as JsonArray??throw new InvalidDataException("Missing control sets");
 static Guid GuidOf(JsonNode? field)=>Guid.TryParse(field?.ToString(),out var value)?value:Guid.Empty;
 public static IReadOnlyList<MotionTarget> Targets(string layoutJson,string behaviorJson,bool bo3){
  var controls=Controls(Parse(layoutJson),bo3);var behavior=Parse(behaviorJson);var result=new List<MotionTarget>();
  foreach(var kv in controls){if(kv.Value is not JsonObject control)continue;var guid=GuidOf(control["BehaviorGuid"]);var title=control["DisplayName"]?.ToString()??control["Name"]?.ToString()??kv.Key;result.Add(new(kv.Key,title,control["ControlType"]?.ToString()??"",guid));
   if(guid!=Guid.Empty&&Sets(behavior).FirstOrDefault(s=>GuidOf(s?["BehaviorGuid"])==guid) is JsonObject set&&set["AnimationParts"] is JsonArray parts)foreach(var part in parts){var name=part?["Name"]?.ToString()??part?["PartName"]?.ToString();if(!string.IsNullOrWhiteSpace(name))result.Add(new(kv.Key,title+" · "+name,control["ControlType"]?.ToString()??"",guid,name));}
  }return result;
 }
 public static string EmptyBehavior(string window)=>new JsonObject{["Version"]=1,["WindowType"]=window,["ControlBehaviorSets"]=new JsonArray()}.ToJsonString();
 public static TriggerDescriptor Trigger(string eventType,string? camp,string? slotPath,int? slot){
  if(string.IsNullOrWhiteSpace(eventType))throw new InvalidDataException("Missing event");
  var trigger=new TriggerDescriptor{EventType=eventType};
  if(camp is "Sur" or "Hun")trigger.Filters.Add(new(){Left="Event.Camp",Right=camp,Operator=TriggerFilterOperator.Equals,RightValueKind=TriggerFilterValueKind.Literal});
  if(slot.HasValue&&slotPath is "Event.Index" or "Event.SlotIndex" or "Event.BanIndex" or "Event.PlayerIndex" or "Event.FromIndex" or "Event.ToIndex")trigger.Filters.Add(new(){Left=slotPath!,Right=slot.Value.ToString(CultureInfo.InvariantCulture),Operator=TriggerFilterOperator.Equals,RightValueKind=TriggerFilterValueKind.Literal});
  return trigger;
 }
 public MotionEdit Apply(string layoutJson,string behaviorJson,bool bo3,MotionTarget target,string preset,MotionParameters parameters,TriggerDescriptor trigger,string name,Guid? editingId=null){
  var definition=MotionGraphBuilder.Presets.SingleOrDefault(p=>p.Id==preset)??throw new InvalidDataException("Unknown preset");
  if(definition.Kind==FrontedBehaviorKind.Transition&&trigger.EventType is not ("Selection.CharacterPick" or "Selection.CharacterSwap"))throw new InvalidDataException("Transition requires pick/swap");
  if(string.IsNullOrWhiteSpace(name)||name.Length>256)throw new InvalidDataException("Invalid behavior name");
  if(parameters.DurationMs is <60 or >5000||!double.IsFinite(parameters.DistancePx)||!double.IsFinite(parameters.FromScale))throw new InvalidDataException("Invalid motion parameters");
  var layout=Parse(layoutJson);var behavior=Parse(behaviorJson);var control=Controls(layout,bo3)[target.Key] as JsonObject??throw new InvalidDataException("Control missing");
  var anchor=GuidOf(control["BehaviorGuid"]);bool assigned=anchor==Guid.Empty;
  if(target.BehaviorGuid!=Guid.Empty&&anchor!=target.BehaviorGuid)throw new InvalidOperationException("Control anchor changed");
  if(assigned){if(target.PartName is not null)throw new InvalidDataException("Missing part anchor");anchor=Guid.NewGuid();control["BehaviorGuid"]=anchor.ToString("D");}
  var sets=Sets(behavior);var set=sets.FirstOrDefault(s=>GuidOf(s?["BehaviorGuid"])==anchor) as JsonObject;
  if(set is null){set=new JsonObject{["BehaviorGuid"]=anchor.ToString("D"),["DisplayName"]=target.DisplayName,["AnimationParts"]=new JsonArray(),["Behaviors"]=new JsonArray()};sets.Add((JsonNode)set);}
  if(target.PartName is not null&&(!(set["AnimationParts"] is JsonArray parts)||!parts.Any(p=>(p?["Name"]?.ToString()??p?["PartName"]?.ToString())==target.PartName)))throw new InvalidOperationException("Animation part removed");
  var graph=builder.Build(preset,parameters,trigger,name,target.PartName is null?"Self":$"part:{anchor:D}:{target.PartName}");
  var list=set["Behaviors"]!.AsArray();int existing=-1;
  if(editingId.HasValue){for(int i=0;i<list.Count;i++)if(GuidOf(list[i]?["BehaviorId"])==editingId.Value){existing=i;break;}if(existing<0)throw new InvalidOperationException("Behavior changed or removed");graph.BehaviorId=editingId.Value;}
  var compiled=JsonSerializer.SerializeToNode(graph,MotionJson.Default.FrontedBehavior)!;
  if(existing>=0)list[existing]=compiled;else list.Add((JsonNode)compiled);
  return new(layout.ToJsonString(JsonOptions),behavior.ToJsonString(JsonOptions),anchor,graph.BehaviorId,assigned,parameters,preset,trigger.EventType);
 }
 public static string Delete(string behaviorJson,Guid anchor,Guid id){var doc=Parse(behaviorJson);var set=Sets(doc).FirstOrDefault(s=>GuidOf(s?["BehaviorGuid"])==anchor) as JsonObject??throw new InvalidOperationException("Anchor missing");var list=set["Behaviors"]!.AsArray();var item=list.FirstOrDefault(s=>GuidOf(s?["BehaviorId"])==id)??throw new InvalidOperationException("Behavior missing");list.Remove(item);return doc.ToJsonString(JsonOptions);}
 public static TriggerDescriptor? ReadTrigger(string behaviorJson,Guid anchor,Guid id){var set=Sets(Parse(behaviorJson)).FirstOrDefault(s=>GuidOf(s?["BehaviorGuid"])==anchor);var item=(set?["Behaviors"] as JsonArray)?.FirstOrDefault(b=>GuidOf(b?["BehaviorId"])==id);if(item is null)return null;var name=item["Kind"]?.ToString() switch{"Transition"=>"TransitionTrigger","Loop"=>"StartTrigger",_=>"Trigger"};return item[name]?.Deserialize(MotionJson.Default.TriggerDescriptor);}
 public static IReadOnlyList<(Guid Id,string Name,string Kind)> Existing(string behaviorJson,Guid anchor){var set=Sets(Parse(behaviorJson)).FirstOrDefault(s=>GuidOf(s?["BehaviorGuid"])==anchor);return set?["Behaviors"] is JsonArray list?list.Select(b=>(GuidOf(b?["BehaviorId"]),b?["Name"]?.ToString()??"",b?["Kind"]?.ToString()??"")).ToArray():[];}
}




