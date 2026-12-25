using System.Text.Json;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI.Frontend;
// Changes are made on a copy of the original raw document, retaining unknown properties.
public sealed class FrontedDesignerDocument
{
 JsonObject data; readonly Stack<string> undo=new(),redo=new();
 public bool IsBo3{get;set;}
 public bool CanUndo=>undo.Count>0;public bool CanRedo=>redo.Count>0;
 public FrontedLayout Layout=>FrontedLayout.Parse(data.ToJsonString(),IsBo3);
 public FrontedDesignerDocument(FrontedLayout layout){data=JsonNode.Parse(layout.Raw.GetRawText())!.AsObject();IsBo3=layout.IsBo3;}
 JsonObject Scope()=>IsBo3&&data["CanvasSettings"]?["EnableBoModeStates"]?.GetValue<bool>()==true&&data["CanvasSettings"]?["BoModeStates"]?["Bo3"] is JsonObject bo?bo:data["ControlLayout"]!.AsObject();
 JsonObject Controls()=>Scope()["Controls"]!.AsObject();
 public void Set(string name,string property,JsonNode? value)=>Apply(()=>{if(Controls()[name] is not JsonObject obj)throw new KeyNotFoundException(name);obj[property]=value?.DeepClone();});
 public void SetWindow(string property,JsonNode? value)=>Apply(()=>data["WindowSettings"]!.AsObject()[property]=value?.DeepClone());
 public void SetCanvas(string property,JsonNode? value)=>Apply(()=>data["CanvasSettings"]!.AsObject()[property]=value?.DeepClone());
 public void SetBackground(string? path)=>Apply(()=>{var node=IsBo3&&data["CanvasSettings"]?["EnableBoModeStates"]?.GetValue<bool>()==true&&data["CanvasSettings"]?["BoModeStates"]?["Bo3"] is JsonObject alt?alt:data["CanvasSettings"]!.AsObject();node["BackgroundImage"]=path;});
 public void Move(string name,double x,double y,double? w=null,double? h=null)=>Apply(()=>{
  if(Controls()[name] is not JsonObject obj)throw new KeyNotFoundException(name);
  obj["Left"]=x;obj["Top"]=y;if(w!=null)obj["Width"]=w.Value;if(h!=null)obj["Height"]=h.Value;
 });
 public void Remove(string name)=>Apply(()=>{if(!Controls().Remove(name))throw new KeyNotFoundException(name);});
 public void Duplicate(string name,string newName)=>Apply(()=>{
  if(Controls().ContainsKey(newName)||string.IsNullOrWhiteSpace(newName))throw new ArgumentException("Name already exists.");
  var copy=Controls()[name]?.DeepClone().AsObject()??throw new KeyNotFoundException(name);
  if(copy.ContainsKey("BehaviorGuid"))copy["BehaviorGuid"]=Guid.NewGuid().ToString();
  Controls()[newName]=copy;
 });
 public void Add(string name,JsonObject content)=>Apply(()=>{
  if(string.IsNullOrWhiteSpace(name)||Controls().ContainsKey(name))throw new ArgumentException("Name already exists.");var copy=content.DeepClone().AsObject();if(copy["BehaviorGuid"] is null)copy["BehaviorGuid"]=Guid.NewGuid().ToString();Controls()[name]=copy;
 });
 public void EnableBo3(bool enabled)=>Apply(()=>{
  var canvas=data["CanvasSettings"]!.AsObject();canvas["EnableBoModeStates"]=enabled;
  if(enabled){if(canvas["BoModeStates"] is not JsonObject states)canvas["BoModeStates"]=states=new JsonObject();
   if(states["Bo3"] is not JsonObject){var original=data["ControlLayout"]!.DeepClone().AsObject();original["BackgroundImage"]=canvas["BackgroundImage"]?.DeepClone();states["Bo3"]=original;}}
 });
 void Apply(Action mutate){string old=data.ToJsonString();try{mutate();_=Layout;}catch{data=JsonNode.Parse(old)!.AsObject();throw;}undo.Push(old);redo.Clear();}
 public void Undo(){if(undo.TryPop(out var previous)){redo.Push(data.ToJsonString());data=JsonNode.Parse(previous)!.AsObject();}}
 public void Redo(){if(redo.TryPop(out var next)){undo.Push(data.ToJsonString());data=JsonNode.Parse(next)!.AsObject();}}
 public void SaveNew(string path){var json=data.ToJsonString(new JsonSerializerOptions{WriteIndented=true});using var s=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var w=new StreamWriter(s);w.Write(json);}
}


