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
 public void SetWindowOptions(double width,double height,double? left,double? top,bool transparent,bool topmost,string color,string stretch)=>Apply(()=>{
  if(!double.IsFinite(width)||!double.IsFinite(height)||width<1||height<1||width>16384||height>16384||left is {} x&&!double.IsFinite(x)||top is {} y&&!double.IsFinite(y))throw new InvalidDataException("Invalid window geometry.");
  if(color.Length!=9||color[0]!='#'||!color.Skip(1).All(Uri.IsHexDigit))throw new InvalidDataException("Use #AARRGGBB.");
  if(stretch is not ("None" or "Fill" or "Uniform" or "UniformToFill"))throw new InvalidDataException("Invalid stretch.");
  var n=data["WindowSettings"]!.AsObject();n["WindowWidth"]=width;n["WindowHeight"]=height;n["WindowLeft"]=left;n["WindowTop"]=top;n["AllowsTransparency"]=transparent;n["Topmost"]=topmost;n["BackgroundColor"]=color;n["ViewboxStretch"]=stretch;
 });
 public void SetCanvasSize(double width,double height)=>Apply(()=>{
  if(!double.IsFinite(width)||!double.IsFinite(height)||width<1||height<1||width>16384||height>16384)throw new InvalidDataException("Invalid canvas size.");
  var n=data["CanvasSettings"]!.AsObject();n["CanvasWidth"]=width;n["CanvasHeight"]=height;
 });
 public void AcceptCommittedWindowSettings(JsonElement settings){
  string Rewrite(string source){var n=JsonNode.Parse(source)!.AsObject();n["WindowSettings"]=JsonNode.Parse(settings.GetRawText());return n.ToJsonString();}
  var next=JsonNode.Parse(Rewrite(data.ToJsonString()))!.AsObject();_=FrontedLayout.Parse(next.ToJsonString(),IsBo3);
  var oldUndo=undo.ToArray().Select(Rewrite).ToArray();var oldRedo=redo.ToArray().Select(Rewrite).ToArray();
  data=next;undo.Clear();redo.Clear();foreach(var item in oldUndo.Reverse())undo.Push(item);foreach(var item in oldRedo.Reverse())redo.Push(item);
 }
 public void SetWindow(string property,JsonNode? value)=>Apply(()=>data["WindowSettings"]!.AsObject()[property]=value?.DeepClone());
 public void SetCanvas(string property,JsonNode? value)=>Apply(()=>data["CanvasSettings"]!.AsObject()[property]=value?.DeepClone());
 public void SetBackground(string? path)=>Apply(()=>{var node=IsBo3&&data["CanvasSettings"]?["EnableBoModeStates"]?.GetValue<bool>()==true&&data["CanvasSettings"]?["BoModeStates"]?["Bo3"] is JsonObject alt?alt:data["CanvasSettings"]!.AsObject();node["BackgroundImage"]=path;});
 public void Move(string name,double x,double y,double? w=null,double? h=null)=>Apply(()=>{
  if(Controls()[name] is not JsonObject obj)throw new KeyNotFoundException(name);
  obj["Left"]=x;obj["Top"]=y;if(w!=null)obj["Width"]=w.Value;if(h!=null)obj["Height"]=h.Value;
 });
 public void MoveMany(IEnumerable<FrontedDesignerPlacement> changes)=>Apply(()=>{foreach(var c in changes){if(!double.IsFinite(c.X)||!double.IsFinite(c.Y)||c.Width is {} w&&(!double.IsFinite(w)||w<1)||c.Height is {} h&&(!double.IsFinite(h)||h<1))throw new ArgumentException("Invalid geometry");if(Controls()[c.Name] is not JsonObject item)throw new KeyNotFoundException(c.Name);item["Left"]=c.X;item["Top"]=c.Y;if(c.Width is {} width)item["Width"]=width;if(c.Height is {} height)item["Height"]=height;}});
 public void ResetTo(FrontedLayout layout)=>Apply(()=>{data=JsonNode.Parse(layout.Raw.GetRawText())!.AsObject();});
 public void RemoveMany(IEnumerable<string> names)=>Apply(()=>{foreach(string name in names.Distinct(StringComparer.Ordinal))if(!Controls().Remove(name))throw new KeyNotFoundException(name);});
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



public sealed record FrontedDesignerPlacement(string Name,double X,double Y,double? Width=null,double? Height=null);
