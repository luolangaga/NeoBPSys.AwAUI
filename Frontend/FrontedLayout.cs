// Based on neo-bpsys-wpf's published GPL-3.0 window-centric layout v3 contract.
// Raw fields are retained in JsonElement to preserve unrecognised/plugin-specific data.
using System.Text.Json;
using System.Globalization;
namespace NeoBPSys.AwAUI.Frontend;
public sealed record FrontedControl(string Name,JsonElement Raw)
{
 public string Type=>Raw.Str("ControlType")??"";
 public double X=>Raw.Num("Left",0);
 public double Y=>Raw.Num("Top",0);
 public double? Width=>Raw.OptNum("Width");
 public double? Height=>Raw.OptNum("Height");
 public int ZIndex=>(int)Math.Clamp(Raw.Num("ZIndex"),-1_000_000,1_000_000);
 public bool Visible=>Raw.Str("Visibility") is not ("Collapsed" or "Hidden");
}
public sealed class FrontedLayout
{
 public JsonElement Raw {get;}
 public JsonElement WindowSettings {get;}
 public JsonElement CanvasSettings {get;}
 public JsonElement ControlLayout {get;}
 public JsonElement EffectiveLayout {get;}
 public string? BackgroundImage {get;}
 public bool IsBo3 {get;}
 public bool Bo3Fallback {get;}
 public IReadOnlyList<FrontedControl> Controls {get;}
 public IReadOnlyList<JsonElement> RequiredPlugins {get;}
 public double WindowWidth=>Size(WindowSettings,"WindowWidth",1440);
 public double WindowHeight=>Size(WindowSettings,"WindowHeight",810);
 public double CanvasWidth=>Size(CanvasSettings,"CanvasWidth",1440);
 public double CanvasHeight=>Size(CanvasSettings,"CanvasHeight",810);
 public string Stretch=>WindowSettings.Str("ViewboxStretch")??"Fill";
 public string BackgroundColor=>WindowSettings.Str("BackgroundColor")??"#00000000";
 public bool AllowsTransparency=>WindowSettings.Flag("AllowsTransparency");
 public bool Topmost=>WindowSettings.Flag("Topmost");
 public string DisplayName(string language="zh_Hans")
 {
  var names=Raw.Get("DisplayNames");
  foreach(var key in new[]{language,"zh_Hans","zh_CN","en_US","ja_JP"})
   if(names.Str(key) is {Length:>0} s)return s;
  return "Frontend";
 }
 private FrontedLayout(JsonElement raw,bool isBo3)
 {
  Raw=raw.Clone(); IsBo3=isBo3;
  if(Raw.Num("Version")!=3)throw new InvalidDataException("Unsupported layout version (expected V3).");
  WindowSettings=Raw.RequiredObj("WindowSettings"); CanvasSettings=Raw.RequiredObj("CanvasSettings"); ControlLayout=Raw.RequiredObj("ControlLayout");
  var effective=ControlLayout; BackgroundImage=CanvasSettings.Str("BackgroundImage");
  if(IsBo3&&CanvasSettings.Flag("EnableBoModeStates")){
   var alt=CanvasSettings.Get("BoModeStates").Get("Bo3");
   if(alt.ValueKind==JsonValueKind.Object){effective=alt;BackgroundImage=alt.Str("BackgroundImage");} else Bo3Fallback=true;
  }
  EffectiveLayout=effective;
  _=WindowWidth;_=WindowHeight;_=CanvasWidth;_=CanvasHeight;
  var controls=effective.RequiredObj("Controls"); var all=controls.EnumerateObject().Select(x=>new FrontedControl(x.Name,x.Value.Clone())).ToArray();
  if(all.Length>4096)throw new InvalidDataException("Too many layout controls.");
  foreach(var c in all)
  {
   if(c.Raw.ValueKind!=JsonValueKind.Object || string.IsNullOrEmpty(c.Type) || c.Name.Length>256)throw new InvalidDataException("Malformed control.");
   if(Math.Abs(c.X)>65536 || Math.Abs(c.Y)>65536 || c.Width is >65536 or <0 || c.Height is >65536 or <0)
    throw new InvalidDataException("Unsupported geometry.");
  }
  Controls=all.OrderBy(x=>x.ZIndex).ToArray();
  var deps=effective.Get("RequiredPlugins");
  RequiredPlugins=deps.ValueKind==JsonValueKind.Array?deps.EnumerateArray().Select(x=>x.Clone()).ToArray():Array.Empty<JsonElement>();
 }
 static double Size(JsonElement element,string field,double fallback){var n=element.Num(field,fallback);if(!double.IsFinite(n)||n<1||n>16384)throw new InvalidDataException("Invalid "+field);return n;}
 public static FrontedLayout Load(string path,bool isBo3=false)
 {
  var file=new FileInfo(path);
  if(file.Length>16*1024*1024)throw new InvalidDataException("Layout exceeds size bound.");
  using var stream=file.OpenRead();
  using var doc=JsonDocument.Parse(stream,new JsonDocumentOptions{MaxDepth=96});
  return new FrontedLayout(doc.RootElement,isBo3);
 }
 public static FrontedLayout Parse(string json,bool isBo3=false)
 {
  if(json.Length>16*1024*1024)throw new InvalidDataException("Layout exceeds size bound.");
  using var document=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=96});
  return new FrontedLayout(document.RootElement,isBo3);
 }
 public FrontedLayout WithBoMode(bool isBo3)=>new(Raw,isBo3);
}
public static class FrontedJson
{
 public static JsonElement Get(this JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var value)?value:default;
 public static JsonElement RequiredObj(this JsonElement e,string key){var v=e.Get(key);if(v.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Missing object "+key);return v;}
 public static string? Str(this JsonElement e,string key)=>e.Get(key).ValueKind==JsonValueKind.String?e.Get(key).GetString():null;
 public static double? OptNum(this JsonElement e,string key){var v=e.Get(key);return v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out var d)&&double.IsFinite(d)?d:null;}
 public static double Num(this JsonElement e,string key,double fallback=0)=>e.OptNum(key)??fallback;
 public static bool Flag(this JsonElement e,string key)=>e.Get(key).ValueKind==JsonValueKind.True;
 public static IEnumerable<JsonElement> Items(this JsonElement e,string key){var v=e.Get(key);return v.ValueKind==JsonValueKind.Array?v.EnumerateArray().Select(x=>x.Clone()):Enumerable.Empty<JsonElement>();}
}
public readonly record struct FrontedViewport(double OriginX,double OriginY,double ScaleX,double ScaleY)
{
 public static FrontedViewport Fit(FrontedLayout layout,double width,double height)
 {
  if(width<=0||height<=0||!double.IsFinite(width)||!double.IsFinite(height)) return new(0,0,1,1);
  double sx=width/layout.CanvasWidth,sy=height/layout.CanvasHeight;
  switch(layout.Stretch)
  {
   case "None":sx=sy=1;break;
   case "Uniform":sx=sy=Math.Min(sx,sy);break;
   case "UniformToFill":sx=sy=Math.Max(sx,sy);break;
  }
  return new((width-layout.CanvasWidth*sx)/2,(height-layout.CanvasHeight*sy)/2,sx,sy);
 }
 public double X(double x)=>OriginX+x*ScaleX;
 public double Y(double y)=>OriginY+y*ScaleY;
}
public sealed class FrontedResourceResolver
{
 public string ResourceRoot {get;}
 public string? PackageRoot {get;}
 public string? PackageId {get;}
 public FrontedResourceResolver(string resourceRoot,string? packageRoot=null,string? packageId=null)
 {ResourceRoot=Path.GetFullPath(resourceRoot);PackageRoot=packageRoot==null?null:Path.GetFullPath(packageRoot);PackageId=packageId;}
 public string? Resolve(string? value)
 {
  if(string.IsNullOrWhiteSpace(value))return null;
  if(value.StartsWith("Resources/",StringComparison.OrdinalIgnoreCase))return SafePath(ResourceRoot,"bpui/"+value[10..]);
  if(value.StartsWith("bpui://",StringComparison.OrdinalIgnoreCase)&&PackageRoot!=null&&PackageId!=null&&Uri.TryCreate(value,UriKind.Absolute,out var u)&&u.Host.Equals(PackageId,StringComparison.OrdinalIgnoreCase))
  {
   var relative=Uri.UnescapeDataString(u.AbsolutePath.TrimStart('/'));
   if(relative.StartsWith("resources/",StringComparison.OrdinalIgnoreCase))
    return SafePath(PackageRoot,relative);
  }
  // Exact original built-in asset folders; reject external URLs/absolute paths from untrusted config.
  if(!Path.IsPathRooted(value) && !value.Contains(':'))return SafePath(ResourceRoot,value);
  return null;
 }
 static string? SafePath(string root,string relative)
 {
  if(relative.Contains('\0')||Path.IsPathRooted(relative)||relative.Contains(':'))return null;
  var normalized=relative.Replace('\\','/');
  if(normalized.Split('/').Any(s=>s==".."||s=="."||s.Length==0))return null;
  try
  {
   var path=Path.GetFullPath(Path.Combine(root,normalized));
   if(!path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return null;
   // Refuse per-segment links/reparse points to prevent an imported layout from escaping its package root.
   var current=root;
   if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)return null;
   foreach(var segment in normalized.Split('/')){current=Path.Combine(current,segment);if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return null;}
   return path;
  }
  catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(ArgumentException){return null;}
 }
}
public sealed record FrontedImage(string FilePath,bool Grayscale=false,string? OverlayPath=null);
public sealed record FrontedMapDisplay(string MapName,string? TeamName,string? CampName,FrontedImage? Image,bool IsBanned,bool IsPicking);
public sealed record FrontedScoreCell(string Text,string? Camp);
public interface IFrontedBindingSource
{
 object? Resolve(string path);
 object? ResolveNative(string path)=>Resolve(path);
 event Action? Changed;
 string GetLocalizedText(string key,string fallback)=>fallback;
 string GetGameProgressText(JsonElement config)=>Convert.ToString(Resolve("CurrentGame.GameProgress"),CultureInfo.CurrentCulture)??"";
 string GetMapNameText(JsonElement config)=>Convert.ToString(Resolve("CurrentGame.PickedMap"),CultureInfo.CurrentCulture)??config.Str("EmptyText")??"";
 FrontedMapDisplay? ResolveMap(string mapKey)=>null;
 FrontedScoreCell? ResolveScore(string teamType,string cellId)=>null;
 IReadOnlyList<FrontedImage> ResolveTalent(string kind,int playerIndex)=>Array.Empty<FrontedImage>();
}
public sealed class FrontedDictionarySource : IFrontedBindingSource
{
 readonly Dictionary<string,object?> values=new(StringComparer.Ordinal);
 public object? Resolve(string path)=>values.TryGetValue(path,out var value)?value:null;
 public event Action? Changed;
 public void Set(string path,object? value){values[path]=value;Changed?.Invoke();}
 public void SetMany(IEnumerable<KeyValuePair<string,object?>> items){foreach(var entry in items)values[entry.Key]=entry.Value;Changed?.Invoke();}
}
public static class FrontedText
{
 public static string Resolve(JsonElement control,IFrontedBindingSource bindings,bool native=false)
 {
  var expression=control.Get("TextBinding");
  if(expression.ValueKind!=JsonValueKind.Object)
  {
   var path=control.Str("BindingPath"); if(path!=null)return Convert.ToString((native?bindings.ResolveNative(path):bindings.Resolve(path)),CultureInfo.CurrentCulture)??"";
   if(control.Str("ControlType")=="LocalizedText")return bindings.GetLocalizedText(control.Str("LocalizationKey")??"",control.Str("FallbackText")??"");
   return control.Str("Text")??"";
  }
  var values=new List<object?>();
  foreach(var source in expression.Items("Sources"))
  {
   var path=source.Str("Path");if(string.IsNullOrWhiteSpace(path))continue;
   var value=native?bindings.ResolveNative(path):bindings.Resolve(path);
   if(value!=null&&source.Str("Format") is {Length:>0} fmt&&value is IFormattable format)
   {try{value=format.ToString(fmt,CultureInfo.CurrentCulture);}catch(FormatException){/* retain source */}}
   values.Add(value??expression.Str("NullText")??"");
  }
  string Join()=>string.Join(expression.Str("JoinSeparator")??"",values.Select(v=>Convert.ToString(v,CultureInfo.CurrentCulture)??""));
  if(expression.Str("StringFormat") is {Length:>0} formatString)
  {try{return string.Format(CultureInfo.CurrentCulture,formatString,values.ToArray());}catch(FormatException){return expression.Str("FallbackText") is {Length:>0} s?s:Join();}}
  return Join();
 }
 public static string Color(string? hex,string fallback="transparent")
 {
  if(hex==null||hex.Length<2||hex[0]!='#')return fallback;
  if(!uint.TryParse(hex.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var c))return fallback;
  if(hex.Length==7)return hex;
  if(hex.Length==9)return FormattableString.Invariant($"rgba({(c>>16)&255},{(c>>8)&255},{c&255},{(c>>24)/255d:0.####})");
  return fallback;
 }
}


