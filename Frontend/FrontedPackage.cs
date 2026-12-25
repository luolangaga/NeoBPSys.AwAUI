using System.IO.Compression;
using System.Text.Json;
using System.Security.Cryptography;
namespace NeoBPSys.AwAUI.Frontend;
// Original window-centric .bpui v3 manifest reader. Does not deserialize unknown
// fields or mutate source package; safe extraction accepts explicit fresh target.
public sealed record FrontedPackageEntry(string Window,string Path);
public sealed class FrontedPackage
{
 public string Root {get;}
 public string PackageId {get;}
 public JsonElement Manifest {get;}
 public IReadOnlyList<FrontedPackageEntry> Windows {get;}
 FrontedPackage(string root,JsonElement manifest)
 {
  Root=Path.GetFullPath(root);Manifest=manifest.Clone();
  if(Manifest.Str("Format")!="neo-bpsys-bpui"||Manifest.Num("FormatVersion")!=3||Manifest.Str("LayoutModel")!="WindowCentric"||Manifest.Num("LayoutSchemaVersion")!=3)throw new InvalidDataException("Unsupported BPUI v3 format.");
  PackageId=manifest.Str("PackageId")??throw new InvalidDataException("Missing PackageId.");
  if(PackageId.Length<1||PackageId.Length>200||PackageId.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not '.' and not '-' and not '_'))throw new InvalidDataException("Invalid PackageId.");
  Windows=Manifest.Get("Content").Items("Layouts").Concat(Manifest.Get("Content").Items("CustomWindows")).Select(x=>new FrontedPackageEntry(x.Str("Window")??throw new InvalidDataException("Missing Window"),x.Str("Path")??throw new InvalidDataException("Missing layout path"))).ToArray();
  if(Windows.Count==0||Windows.Count>256||Windows.Select(x=>x.Window).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Windows.Count)
   throw new InvalidDataException("Invalid window manifest entries.");
  foreach(var resource in Manifest.Get("Content").Items("Resources"))
  {
   var rp=resource.Str("Path")??throw new InvalidDataException("Missing resource path.");
   if(!rp.StartsWith("resources/",StringComparison.Ordinal))throw new InvalidDataException("Invalid resource path.");
   using var stream=File.OpenRead(ResolveSafe(Root,rp));
   if(resource.Str("Sha256") is {Length:>0} hash&&!Convert.ToHexString(SHA256.HashData(stream)).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Resource SHA256 mismatch: "+rp);
  }
  foreach(var e in Windows)
  {
   if(!e.Path.StartsWith("FrontedLayouts/",StringComparison.Ordinal)||!e.Path.EndsWith(".json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Invalid layout file.");
   _=OpenLayout(e.Window,false);
  }
 }
 public static FrontedPackage LoadDirectory(string directory)
 {
  var root=Path.GetFullPath(directory);
  var file=ResolveSafe(root,"manifest.json");
  if(!File.Exists(file)||new FileInfo(file).Length>1024*1024)throw new InvalidDataException("Missing or oversized manifest.");
  using var data=File.OpenRead(file);
  using var doc=JsonDocument.Parse(data,new JsonDocumentOptions{MaxDepth=64});
  return new FrontedPackage(root,doc.RootElement);
 }
 public string LayoutPath(string window){var item=Windows.FirstOrDefault(w=>w.Window.Equals(window,StringComparison.Ordinal))??throw new KeyNotFoundException("No manifest entry: "+window);return ResolveSafe(Root,item.Path);}
 public FrontedLayout OpenLayout(string window,bool isBo3)=>FrontedLayout.Load(LayoutPath(window),isBo3);
 public FrontedResourceResolver CreateResourceResolver(string builtinResources)=>new(builtinResources,Root,PackageId);
 public static FrontedPackage Extract(string archivePath,string freshDirectory)
 {
  // Validate archive and all sizes/names before copying. Original .bpui stays untouched.
  string target=Path.GetFullPath(freshDirectory);
  for(string? current=Path.GetDirectoryName(target);current!=null;current=Path.GetDirectoryName(current))if(Directory.Exists(current)&&(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Import path crosses a link.");
  if(Directory.Exists(target)||File.Exists(target))throw new IOException("Destination must not exist.");
  using var input=File.OpenRead(archivePath);
  using var zip=new ZipArchive(input,ZipArchiveMode.Read);
  if(zip.Entries.Count>4096)throw new InvalidDataException("Archive entry limit.");
  long total=0;
  var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var entries=new List<(ZipArchiveEntry Entry,string Path)>();
  foreach(var e in zip.Entries)
  {
   var path=e.FullName.Replace('\\','/');
   bool dir=path.EndsWith('/');
   if(dir)path=path.TrimEnd('/');
   var dest=ResolveSafe(target,path);
   if(!names.Add(path))throw new InvalidDataException("Duplicate archive path.");
   // Reject unix symlink types and Windows reparse-point flags.
   if((((uint)e.ExternalAttributes>>16)&0xf000)==0xa000||(e.ExternalAttributes&(int)FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Links are not imported.");
   if(e.Length<0||e.Length>64*1024*1024||total>512L*1024*1024-e.Length)throw new InvalidDataException("Archive size limit.");
   total+=e.Length;
   if(!dir)entries.Add((e,dest));
  }
  if(!names.Contains("manifest.json"))throw new InvalidDataException("Manifest missing.");
  var manifestEntry=zip.Entries.FirstOrDefault(e=>e.FullName.Equals("manifest.json",StringComparison.Ordinal));
  if(manifestEntry is null||manifestEntry.Length==0||manifestEntry.Length>1024*1024)throw new InvalidDataException("Missing or oversized manifest.");
  using(var m=manifestEntry.Open())
  using(var parsed=JsonDocument.Parse(m,new JsonDocumentOptions{MaxDepth=64}))
  {
   var json=parsed.RootElement;
   if(json.Str("Format")!="neo-bpsys-bpui"||json.Num("FormatVersion")!=3||json.Str("LayoutModel")!="WindowCentric"||json.Num("LayoutSchemaVersion")!=3)throw new InvalidDataException("Unsupported BPUI v3 format.");
   var id=json.Str("PackageId")??throw new InvalidDataException("PackageId missing.");
   if(id.Length<1||id.Length>200||id.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not '.' and not '-' and not '_'))throw new InvalidDataException("Invalid PackageId.");
   var declared=json.Get("Content").Items("Layouts").Concat(json.Get("Content").Items("CustomWindows")).ToArray();
   if(declared.Length==0||declared.Length>256||declared.Select(x=>x.Str("Window")).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=declared.Length)throw new InvalidDataException("Invalid declared windows.");
   foreach(var layout in declared){
    var rel=layout.Str("Path")??throw new InvalidDataException("Missing layout path.");
    if(!rel.StartsWith("FrontedLayouts/",StringComparison.Ordinal)||!rel.EndsWith(".json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Invalid layout path.");
    var entry=zip.GetEntry(rel)??throw new InvalidDataException("Missing declared layout.");
    if(entry.Length>16*1024*1024)throw new InvalidDataException("Layout too large.");
    using var stream=entry.Open();using var reader=new StreamReader(stream);_=FrontedLayout.Parse(reader.ReadToEnd()); 
   }
   foreach(var resource in json.Get("Content").Items("Resources")){
    var rel=resource.Str("Path")??throw new InvalidDataException("Missing resource path.");
    if(!rel.StartsWith("resources/",StringComparison.Ordinal))throw new InvalidDataException("Invalid resource path.");
    var entry=zip.GetEntry(rel)??throw new InvalidDataException("Missing declared resource.");
    if(resource.Str("Sha256") is {Length:>0} hash){using var stream=entry.Open();if(!Convert.ToHexString(SHA256.HashData(stream)).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Resource SHA256 mismatch.");}
   }
  }
  // Validate file-vs-directory collisions before extraction.
  foreach(var name in names)
  {
   string? p=Path.GetDirectoryName(name)?.Replace('\\','/');
   while(!string.IsNullOrEmpty(p)){if(entries.Any(x=>x.Path.Equals(ResolveSafe(target,p),StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("File/directory collision.");p=Path.GetDirectoryName(p)?.Replace('\\','/');}
  }
  Directory.CreateDirectory(target);
  // Copy using CreateNew; bounded entry stream prevents expansion beyond advertised sizes.
  foreach(var x in entries)
  {
   Directory.CreateDirectory(Path.GetDirectoryName(x.Path)!);
   using var source=x.Entry.Open();
   using var output=new FileStream(x.Path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
   var b=new byte[81920];long n=0;int read;
   while((read=source.Read(b))!=0){n+=read;if(n>x.Entry.Length)throw new InvalidDataException("Archive expanded past entry length.");output.Write(b,0,read);}
   if(n!=x.Entry.Length)throw new InvalidDataException("Truncated archive.");
  }
  return LoadDirectory(target);
 }
 internal static string ResolveSafe(string root,string relative)
 {
  if(string.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative)||relative.Contains(':')||relative.Contains('\0'))throw new InvalidDataException("Unsafe BPUI path.");
  var parts=relative.Replace('\\','/').Split('/');
  if(parts.Any(x=>x is "." or ".."||x.Length==0||x.EndsWith('.')||x.EndsWith(' ')))throw new InvalidDataException("Unsafe BPUI path.");
  var prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
  var path=Path.GetFullPath(Path.Combine(root,string.Join(Path.DirectorySeparatorChar,parts)));
  if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unsafe BPUI path.");
  var current=root;
  foreach(var part in parts){current=Path.Combine(current,part);if((File.Exists(current)||Directory.Exists(current))&&(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Link in package path.");}
  return path;
 }
}



