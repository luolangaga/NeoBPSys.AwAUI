using System.Buffers.Binary;
using System.Text.Json;
using neo_bpsys_wpf.Core.Services.Viewer3D;
namespace neo_bpsys_wpf.Core.Services;
internal static class Viewer3DLegacyMigration
{
 const string Prefix="Plugins/3DViewerIDV/",Target="PluginConfigs/3DViewerIDV/wwwroot/";
 static bool Segment(string s)=>Viewer3DService.SafeSegment(s);
 static bool SceneId(string s)=>s.Length is >0 and <=64&&s is not "." and not ".."&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-');
 static bool Model(string p)=>Path.GetExtension(p).ToLowerInvariant() is ".gltf" or ".glb";
 static bool PassiveModelAsset(string p)=>Path.GetExtension(p).ToLowerInvariant() is ".gltf" or ".glb" or ".bin" or ".png" or ".jpg" or ".jpeg" or ".webp";
 internal static bool IsAllowed(string relative)=>TryGetTarget(relative,out _);
 internal static bool TryGetTarget(string relative,out string target){
  target="";var normalized=relative.Replace('\\','/');if(!normalized.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase))return false;
  var rest=normalized[Prefix.Length..];if(rest.Equals("Settings.json",StringComparison.OrdinalIgnoreCase)){target=Target+"Settings.json";return true;}
  if(!rest.StartsWith("wwwroot/",StringComparison.OrdinalIgnoreCase))return false;
  rest=rest[8..];var parts=rest.Split('/');if(parts.Any(s=>!Segment(s)))return false;
  if(parts.Length==1&&rest is "viewer_settings.json" or "keyframe_animations.json" or "theatre_state.json" or "custom_scales.json"){target=Target+rest;return true;}
  if(rest=="assets/scene.glb"){target=Target+rest;return true;}
  if(parts.Length>=3&&parts[0] is "hunters" or "survivors"&&PassiveModelAsset(rest)){target=Target+rest;return true;}
  if(parts.Length>=3&&parts[0]=="scenes"&&SceneId(parts[1])){
   if(parts.Length==3&&parts[2] is "settings.json" or "scene.glb"){target=Target+(parts[1] is "scene1" or "default"?(parts[2]=="scene.glb"?"assets/scene.glb":"viewer_settings.json"):rest);return true;}
   if(parts.Length==4&&parts[2]=="assets"&&Model(parts[3])){target=Target+(parts[1]=="default"?"scenes/scene1/assets/"+parts[3]:rest);return true;}
  }return false;
 }
 internal static bool Validate(string source,string relative){
  // Files are already copied into transaction-owned staging, never inspect a user's live source.
  var ext=Path.GetExtension(relative).ToLowerInvariant();
  if(ext==".json"){using var doc=JsonDocument.Parse(File.ReadAllBytes(source),new JsonDocumentOptions{MaxDepth=128});
   if(doc.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))throw new InvalidDataException("Invalid JSON object/array.");
   if(relative.EndsWith("/3DViewerIDV/Settings.json",StringComparison.OrdinalIgnoreCase)){
    if(!doc.RootElement.TryGetProperty("WebServerPort",out var v)||!v.TryGetInt32(out var port)||port is <1024 or >65535)throw new InvalidDataException("Invalid old WebServerPort.");
   }return true;
  }
  if(ext is ".glb" or ".gltf"){
   using var file=File.OpenRead(source);Span<byte> prefix=stackalloc byte[20];if(file.Read(prefix)>=20&&prefix[..4].SequenceEqual("glTF"u8)){
    if(BinaryPrimitives.ReadUInt32LittleEndian(prefix[4..])!=2||BinaryPrimitives.ReadUInt32LittleEndian(prefix[8..])!=file.Length||BinaryPrimitives.ReadUInt32LittleEndian(prefix[16..])!=0x4E4F534A)throw new InvalidDataException("Invalid GLB header.");
    int n=checked((int)BinaryPrimitives.ReadUInt32LittleEndian(prefix[12..]));if(n<2||n>16*1024*1024||n>file.Length-20)throw new InvalidDataException("Invalid GLB JSON chunk.");
    byte[] json=new byte[n];file.ReadExactly(json);using var doc=JsonDocument.Parse(json);ValidateReferences(doc.RootElement,source,true);
   }else{if(ext==".glb"||file.Length>16*1024*1024)throw new InvalidDataException("Invalid glTF body.");file.Position=0;using var doc=JsonDocument.Parse(file);ValidateReferences(doc.RootElement,source,false);}
  }
  return true;
 }
 static void ValidateReferences(JsonElement doc,string source,bool embedded){
  if(!doc.TryGetProperty("asset",out _))throw new InvalidDataException("Missing glTF asset.");
  foreach(var kind in new[]{"buffers","images"})if(doc.TryGetProperty(kind,out var ar))foreach(var item in ar.EnumerateArray())if(item.TryGetProperty("uri",out var u)&&u.GetString() is {} value&&!value.StartsWith("data:",StringComparison.Ordinal)){
   if(embedded||Uri.TryCreate(value,UriKind.Absolute,out _)||value.Contains('?')||value.Contains('#'))throw new InvalidDataException("External model resource rejected.");
   var relative=Uri.UnescapeDataString(value);if(!PassiveModelAsset(relative)||!File.Exists(Viewer3DService.Safe(Path.GetDirectoryName(source)!,relative)))throw new InvalidDataException("Missing or unsafe relative model resource.");
  }
 }
}
