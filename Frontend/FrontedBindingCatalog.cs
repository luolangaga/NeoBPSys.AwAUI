using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
namespace NeoBPSys.AwAUI.Frontend;
public sealed record FrontedBindingEntry(string Path,string Name,string Type,IReadOnlyList<string> Filters);
public static class FrontedBindingCatalog
{
 public static IReadOnlyList<FrontedBindingEntry> Load(string resourceRoot)
 {
  var items=new Dictionary<string,FrontedBindingEntry>(StringComparer.Ordinal);
  using(var stream=typeof(FrontedBindingCatalog).Assembly.GetManifestResourceStream("NeoBPSys.FrontedBindingCatalog.json"))if(stream!=null)
  { using var doc=JsonDocument.Parse(stream);foreach(var entry in doc.RootElement.EnumerateArray())if(entry.Str("Path") is {} path)items[path]=new(path,entry.Str("Name")??path,entry.Str("Type")??"",entry.Items("Filters").Select(v=>v.GetString()??"").Where(v=>v.Length>0).ToArray()); }
  // Preserve package-specific paths that appear in built-in v3 controls even if absent from the catalog.
  void Visit(JsonElement value,string? type=null){if(value.ValueKind==JsonValueKind.Object){foreach(var p in value.EnumerateObject()){var kind=p.Name switch{"LockVisibilityBindingPath" or "PickingBorderVisibilityBindingPath"=>"Boolean","FillBindingPath" or "ColorBindingPath" or "TintBindingPath" or "GradientStartBindingPath" or "GradientEndBindingPath"=>"String","Path" when type=="Sources"=>"Text","BindingPath"=>value.Str("ControlType") switch{"Image"=>"Image","Text" or "LocalizedText"=>"Text",_=>"Any"},_=>null};if(kind!=null&&p.Value.ValueKind==JsonValueKind.String&&p.Value.GetString() is {Length:>0} path&&!items.ContainsKey(path))items[path]=new(path,path,kind,["Any",kind]);Visit(p.Value,p.Name);}}else if(value.ValueKind==JsonValueKind.Array)foreach(var child in value.EnumerateArray())Visit(child,type);}
  var dir=Path.Combine(resourceRoot,"FrontedLayouts");if(Directory.Exists(dir))foreach(var file in Directory.EnumerateFiles(dir,"*.json").Take(32))try{using var doc=JsonDocument.Parse(File.ReadAllText(file));Visit(doc.RootElement);}catch(JsonException){}
  return items.Values.ToArray();
 }
}
public sealed class FrontedTextBindingDraft
{
 public sealed class Source{public Guid Id{get;}=Guid.NewGuid();public string Path="",Name="",Format="";}
 public List<Source> Sources{get;}=[];
 public string StringFormat="",JoinSeparator="",NullText="",FallbackText="";
 public FrontedTextBindingDraft(JsonElement c){var e=c.Get("TextBinding");if(e.ValueKind==JsonValueKind.Object){foreach(var x in e.Items("Sources"))Sources.Add(new(){Path=x.Str("Path")??"",Name=x.Str("DisplayName")??"",Format=x.Str("Format")??""});StringFormat=e.Str("StringFormat")??"";JoinSeparator=e.Str("JoinSeparator")??"";NullText=e.Str("NullText")??"";FallbackText=e.Str("FallbackText")??"";}else if(c.Str("BindingPath") is {Length:>0} p)Sources.Add(new(){Path=p});}
 public void Move(int i,int direction){var j=i+direction;if(i>=0&&i<Sources.Count&&j>=0&&j<Sources.Count)(Sources[i],Sources[j])=(Sources[j],Sources[i]);}
 public JsonObject ToJson(bool validate=true){if(Sources.Count>128)throw new InvalidDataException("Too many text binding sources");if(validate&&Sources.Any(s=>string.IsNullOrWhiteSpace(s.Path)||s.Path.Length>256))throw new InvalidDataException("Invalid empty or oversized binding path");if(validate&&!string.IsNullOrWhiteSpace(StringFormat)){var active=Sources.Count(s=>!string.IsNullOrWhiteSpace(s.Path));try{_ = string.Format(CultureInfo.CurrentCulture,StringFormat,new object?[active]);}catch(FormatException ex){throw new InvalidDataException("Invalid composite format / source indexes",ex);}}var arr=new JsonArray();foreach(var s in Sources)if(!string.IsNullOrWhiteSpace(s.Path))arr.Add((JsonNode)new JsonObject{["Path"]=s.Path.Trim(),["DisplayName"]=string.IsNullOrWhiteSpace(s.Name)?null:s.Name,["Format"]=string.IsNullOrWhiteSpace(s.Format)?null:s.Format});return new(){["Sources"]=arr,["StringFormat"]=string.IsNullOrWhiteSpace(StringFormat)?null:StringFormat,["JoinSeparator"]=JoinSeparator,["NullText"]=NullText,["FallbackText"]=FallbackText};}
 public string Preview(IFrontedBindingSource bindings){using var doc=JsonDocument.Parse(new JsonObject{["TextBinding"]=ToJson(false)}.ToJsonString());return FrontedText.Resolve(doc.RootElement,bindings);}
}
