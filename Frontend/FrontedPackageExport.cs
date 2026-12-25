using System.IO.Compression;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI.Frontend;
public static class FrontedPackageExport
{
 // Export new archive without writing to installed package. Retains all package entries and metadata.
 public static void SaveNew(string archivePath,string window,FrontedLayout edited,FrontedPackage? package=null,string? builtinBehaviorPath=null)
 {
  if(string.IsNullOrWhiteSpace(window)||window.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not '_' and not '-'))throw new InvalidDataException("Invalid window ID.");
  var manifest=package is null?new JsonObject{["Format"]="neo-bpsys-bpui",["FormatVersion"]=3,["LayoutModel"]="WindowCentric",["LayoutSchemaVersion"]=3,["PackageId"]="local-"+Guid.NewGuid().ToString("N"),["Name"]=edited.DisplayName(),["Content"]=new JsonObject{["Layouts"]=new JsonArray(new JsonObject{["Window"]=window,["Path"]="FrontedLayouts/"+window+".json"}),["Resources"]=new JsonArray()}}:
   JsonNode.Parse(package.Manifest.GetRawText())!.AsObject();
  string entryPath=package?.Windows.FirstOrDefault(w=>w.Window==window)?.Path??"FrontedLayouts/"+window+".json";
  using var file=new FileStream(archivePath,FileMode.CreateNew,FileAccess.Write);
  using var zip=new ZipArchive(file,ZipArchiveMode.Create);
  void PutText(string name,string text){using var writer=new StreamWriter(zip.CreateEntry(name,CompressionLevel.Optimal).Open());writer.Write(text);}
  PutText("manifest.json",manifest.ToJsonString());
  PutText(entryPath,edited.Raw.GetRawText());
  if(package!=null)
  {
   // Only files under declared package directories; preserve unknown resource/behavior extension data.
   var opts=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false};
   foreach(var path in Directory.EnumerateFiles(package.Root,"*",opts))
   {
    var rel=Path.GetRelativePath(package.Root,path).Replace('\\','/');
    if(rel.Equals("manifest.json",StringComparison.OrdinalIgnoreCase)||rel.Equals(entryPath,StringComparison.OrdinalIgnoreCase)||builtinBehaviorPath!=null&&rel.Equals("FrontedBehaviors/"+window+".behaviors.json",StringComparison.OrdinalIgnoreCase))continue;
    if(rel.StartsWith("FrontedLayouts/",StringComparison.Ordinal)||rel.StartsWith("FrontedBehaviors/",StringComparison.Ordinal)||rel.StartsWith("resources/",StringComparison.Ordinal)||rel.StartsWith("preview/",StringComparison.Ordinal))zip.CreateEntryFromFile(path,rel,CompressionLevel.Optimal);
   }
  }
  if(builtinBehaviorPath is not null&&File.Exists(builtinBehaviorPath))zip.CreateEntryFromFile(builtinBehaviorPath,"FrontedBehaviors/"+window+".behaviors.json",CompressionLevel.Optimal);
 }
}


