using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace NeoBPSys.AwAUI.Frontend;
public sealed record FrontedResourceItem(string Id,string Path,string Uri,string Kind,string Sha256);
public sealed class FrontedPackageWorkspace
{
 public string Root{get;}
 public FrontedPackage Package=>FrontedPackage.LoadDirectory(Root);
 public FrontedPackageWorkspace(string root){Root=Path.GetFullPath(root);_=Package;}
 static JsonObject ReadManifest(string root)=>JsonNode.Parse(File.ReadAllText(Path.Combine(root,"manifest.json")))!.AsObject();
 JsonObject ReadManifest()=>ReadManifest(Root);
 static void WriteManifest(string root,JsonObject data,bool overwrite)
 {
  var file=Path.Combine(root,"manifest.json");var temp=Path.Combine(root,"manifest-"+Guid.NewGuid().ToString("N")+".tmp");
  File.WriteAllText(temp,data.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));File.Move(temp,file,overwrite);
 }
 static JsonArray Array(JsonObject obj,string key){if(obj[key] is not JsonArray a)obj[key]=a=new();return a;}
 static JsonObject Content(JsonObject m)=>m["Content"]!.AsObject();
 static string SafeId(string key)
 {
  if(string.IsNullOrWhiteSpace(key)||key.Length>100||key.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not '_' and not '-'))throw new InvalidDataException("Window id must use ASCII letters, digits, underscore or dash.");
  return key;
 }
 static string UniqueRoot(string store)
 {
  var root=Path.Combine(Path.GetFullPath(store),Guid.NewGuid().ToString("N"),"layout");
  Directory.CreateDirectory(root);return root;
 }
 public static FrontedPackageWorkspace CreateDefault(string store,string resources,string name)
 {
  var root=UniqueRoot(store);Directory.CreateDirectory(Path.Combine(root,"FrontedLayouts"));Directory.CreateDirectory(Path.Combine(root,"FrontedBehaviors"));
  var layouts=new JsonArray();
  foreach(var file in Directory.EnumerateFiles(Path.Combine(resources,"FrontedLayouts"),"*.json")){
   var key=Path.GetFileNameWithoutExtension(file);_=FrontedLayout.Load(file);File.Copy(file,Path.Combine(root,"FrontedLayouts",key+".json"));layouts.Add((JsonNode)new JsonObject{["Window"]=key,["Path"]="FrontedLayouts/"+key+".json"});
   var behavior=Path.Combine(resources,"FrontedBehaviors",key+".behaviors.json");if(File.Exists(behavior))File.Copy(behavior,Path.Combine(root,"FrontedBehaviors",key+".behaviors.json"));
  }
  var manifest=new JsonObject{["Format"]="neo-bpsys-bpui",["FormatVersion"]=3,["LayoutModel"]="WindowCentric",["LayoutSchemaVersion"]=3,["PackageId"]="local-"+Guid.NewGuid().ToString("N"),["Name"]=name.Trim(),["Content"]=new JsonObject{["Layouts"]=layouts,["CustomWindows"]=new JsonArray(),["Resources"]=new JsonArray()}};
  WriteManifest(root,manifest,false);return new(root);
 }
 public string SaveWindowLayout(string key,FrontedLayout layout,bool allowNewBuiltIn=false)
 {
  var current=Package;var entry=current.Windows.FirstOrDefault(w=>w.Window==key);
  if(entry is null&&!allowNewBuiltIn)throw new KeyNotFoundException(key);
  string relative=entry?.Path??"FrontedLayouts/"+SafeId(key)+".json";
  string path=FrontedPackage.ResolveSafe(Root,relative);
  Directory.CreateDirectory(Path.GetDirectoryName(path)!);string temp=Path.Combine(Path.GetDirectoryName(path)!,"layout-"+Guid.NewGuid().ToString("N")+".tmp");
  try{File.WriteAllText(temp,layout.Raw.GetRawText());_=FrontedLayout.Load(temp,false);File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}
  if(entry is null){var manifest=ReadManifest();Array(Content(manifest),"Layouts").Add((JsonNode)new JsonObject{["Window"]=key,["Path"]=relative});WriteManifest(Root,manifest,true);}
  return path;
 }
 public string SaveWindowBehavior(string key,string sourcePath)
 {
  string name=SafeId(key);string path=FrontedPackage.ResolveSafe(Root,"FrontedBehaviors/"+name+".behaviors.json");
  var document=new FrontedBehaviorDocument(sourcePath,key);var raw=document.Snapshot().ToJsonString(new JsonSerializerOptions{WriteIndented=true});
  Directory.CreateDirectory(Path.GetDirectoryName(path)!);var temp=Path.Combine(Path.GetDirectoryName(path)!,"behavior-"+Guid.NewGuid().ToString("N")+".tmp");
  try{File.WriteAllText(temp,raw);_=new FrontedBehaviorDocument(temp,key);File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}return path;
 }
 public FrontedPackageWorkspace Duplicate(string store,string name,IReadOnlyDictionary<string,string>? layoutOverrides=null,IReadOnlyDictionary<string,string>? behaviorOverrides=null)
 {
  var source=Package;var root=UniqueRoot(store);var oldId=source.PackageId;var newId="local-"+Guid.NewGuid().ToString("N");
  var options=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint};
  foreach(var path in Directory.EnumerateFiles(Root,"*",options)){
   var relative=Path.GetRelativePath(Root,path).Replace('\\','/');if(relative=="manifest.json")continue;
   if(!relative.StartsWith("FrontedLayouts/")&&!relative.StartsWith("FrontedBehaviors/")&&!relative.StartsWith("resources/")&&!relative.StartsWith("preview/"))continue;
   var target=Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar));Directory.CreateDirectory(Path.GetDirectoryName(target)!);
   if(relative.StartsWith("FrontedLayouts/")||relative.StartsWith("FrontedBehaviors/"))File.WriteAllText(target,File.ReadAllText(path).Replace("bpui://"+oldId+"/","bpui://"+newId+"/",StringComparison.Ordinal));else File.Copy(path,target);
  }
  foreach(var window in source.Windows){if(layoutOverrides?.TryGetValue(window.Window,out var layout)==true){var validated=FrontedLayout.Load(layout);var target=Path.Combine(root,window.Path.Replace('/',Path.DirectorySeparatorChar));File.WriteAllText(target,validated.Raw.GetRawText().Replace("bpui://"+oldId+"/","bpui://"+newId+"/",StringComparison.Ordinal));}if(behaviorOverrides?.TryGetValue(window.Window,out var behavior)==true){var target=Path.Combine(root,"FrontedBehaviors",window.Window+".behaviors.json");Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.WriteAllText(target,File.ReadAllText(behavior).Replace("bpui://"+oldId+"/","bpui://"+newId+"/",StringComparison.Ordinal));}}
  var manifest=JsonNode.Parse(source.Manifest.GetRawText().Replace("bpui://"+oldId+"/","bpui://"+newId+"/",StringComparison.Ordinal))!.AsObject();manifest["PackageId"]=newId;manifest["Name"]=name.Trim();
  WriteManifest(root,manifest,false);return new(root);
 }
 public void Rename(string name)
 {
  if(string.IsNullOrWhiteSpace(name)||name.Length>120)throw new ArgumentException("Invalid name.");
  var manifest=ReadManifest();manifest["Name"]=name.Trim();WriteManifest(Root,manifest,true);
 }
 public void AddCustomWindow(string key,string name,double width,double height)
 {
  key=SafeId(key);if(width<1||height<1||width>16384||height>16384)throw new ArgumentException("Invalid dimensions.");
  var manifest=ReadManifest();if(Package.Windows.Any(w=>w.Window.Equals(key,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Window already exists.");
  string rel="FrontedLayouts/"+key+".json";var file=Path.Combine(Root,"FrontedLayouts",key+".json");Directory.CreateDirectory(Path.GetDirectoryName(file)!);
  var layout=new JsonObject{["Version"]=3,["DisplayNames"]=new JsonObject{["zh_Hans"]=name,["en_US"]=name,["ja_JP"]=name},["WindowSettings"]=new JsonObject{["WindowWidth"]=width,["WindowHeight"]=height,["AllowsTransparency"]=true,["BackgroundColor"]="#00000000",["Topmost"]=false,["ViewboxStretch"]="Fill"},["CanvasSettings"]=new JsonObject{["CanvasWidth"]=width,["CanvasHeight"]=height,["EnableBoModeStates"]=false,["BoModeStates"]=new JsonObject()},["ControlLayout"]=new JsonObject{["RequiredPlugins"]=new JsonArray(),["Controls"]=new JsonObject()}};
  _=FrontedLayout.Parse(layout.ToJsonString());using(var stream=new FileStream(file,FileMode.CreateNew))using(var writer=new StreamWriter(stream))writer.Write(layout.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
  Array(Content(manifest),"CustomWindows").Add((JsonNode)new JsonObject{["Window"]=key,["Path"]=rel});WriteManifest(Root,manifest,true);
 }
 public bool RemoveCustomWindow(string key)
 {
  key=SafeId(key);var manifest=ReadManifest();var customs=Array(Content(manifest),"CustomWindows");var item=customs.FirstOrDefault(n=>n?["Window"]?.ToString()==key);
  if(item is null)return false;customs.Remove(item);WriteManifest(Root,manifest,true);
  // Preserve original document and behavior in package-local archive; export ignores archives.
  var archive=Path.Combine(Root,"archive",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(archive);
  foreach(var file in new[]{Path.Combine(Root,"FrontedLayouts",key+".json"),Path.Combine(Root,"FrontedBehaviors",key+".behaviors.json")})if(File.Exists(file))File.Move(file,Path.Combine(archive,Path.GetFileName(file)));
  return true;
 }
 public IReadOnlyList<FrontedResourceItem> Resources()=>Package.Manifest.Get("Content").Items("Resources").Select(i=>new FrontedResourceItem(i.Str("Id")??"",i.Str("Path")??"",i.Str("Uri")??"",i.Str("Kind")??"",i.Str("Sha256")??"")).ToArray();
 public FrontedResourceItem ImportResource(string chosen)
 {
  var manifest=ReadManifest();var packageId=manifest["PackageId"]!.ToString();var path=Path.GetFullPath(chosen);var info=new FileInfo(path);if(!info.Exists||info.Length>64L*1024*1024||info.Length==0||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid resource.");
  var ext=Path.GetExtension(path).ToLowerInvariant();bool font=ext is ".otf" or ".ttf" or ".ttc";bool image=ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".ico" or ".tif" or ".tiff" or ".svg";
  if(!font&&!image)throw new InvalidDataException("Unsupported resource");
  var folder=font?"fonts":"images";string sha;using(var stream=File.OpenRead(path))sha=Convert.ToHexString(SHA256.HashData(stream));
  var relative="resources/"+folder+"/"+sha[..20].ToLowerInvariant()+ext;
  var existing=Resources().FirstOrDefault(r=>r.Path==relative);if(existing!=null)return existing;
  var target=Path.Combine(Root,relative.Replace('/',Path.DirectorySeparatorChar));Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(path,target,false);
  var item=new FrontedResourceItem(Guid.NewGuid().ToString("N"),relative,"bpui://"+packageId+"/"+relative,font?"Font":"Image",sha);
  Array(Content(manifest),"Resources").Add((JsonNode)new JsonObject{["Id"]=item.Id,["Path"]=item.Path,["Uri"]=item.Uri,["Kind"]=item.Kind,["Sha256"]=item.Sha256,["OriginalName"]=Path.GetFileName(path)});WriteManifest(Root,manifest,true);
  return item;
 }
 public bool RemoveResource(string id,IReadOnlyCollection<string>? overrideFiles=null)
 {
  var manifest=ReadManifest();var resources=Array(Content(manifest),"Resources");var node=resources.FirstOrDefault(n=>n?["Id"]?.ToString()==id);if(node is null)return false;
  string uri=node["Uri"]?.ToString()??throw new InvalidDataException("Missing URI");string relative=node["Path"]?.ToString()??throw new InvalidDataException("Missing resource path");
  if(!relative.StartsWith("resources/",StringComparison.Ordinal)||relative.Split('/','\\').Any(s=>s is "." or ".."||s.Contains(':')))throw new InvalidDataException("Unsafe resource path");
  foreach(var folder in new[]{"FrontedLayouts","FrontedBehaviors"})if(Directory.Exists(Path.Combine(Root,folder)))foreach(var file in Directory.EnumerateFiles(Path.Combine(Root,folder),"*.json"))if(File.ReadAllText(file).Contains(uri,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Resource is still referenced by "+Path.GetFileName(file));
  if(overrideFiles!=null)foreach(var file in overrideFiles.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase))if(File.ReadAllText(file).Contains(uri,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Resource is still referenced by an edited layout/behavior: "+Path.GetFileName(file));
  resources.Remove(node);WriteManifest(Root,manifest,true);
  var source=Path.Combine(Root,relative.Replace('/',Path.DirectorySeparatorChar));if(File.Exists(source)){var archive=Path.Combine(Root,"archive",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(archive);File.Move(source,Path.Combine(archive,Path.GetFileName(source)));}
  return true;
 }
}



