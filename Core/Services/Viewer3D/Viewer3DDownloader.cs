/* Original catalog/download semantics adapted from jefcrb/3DViewerIDVPlugin.
 * Local models are never pre-bundled; only explicit user request downloads from the original CDN. */
using System.Net.Http;
using System.Text.Json;
namespace neo_bpsys_wpf.Core.Services.Viewer3D;
public sealed record Viewer3DCatalogEntry(string Camp,string Name,Uri ModelUrl);
public sealed record Viewer3DDownloadProgress(int Completed,int Total,int AlreadyPresent,int Failed,string Current);
public sealed class Viewer3DDownloader
{
 readonly string root,catalog;readonly Func<Uri,CancellationToken,Task<byte[]>>? fixtureFetch;
 public Viewer3DDownloader(string root,string catalog,Func<Uri,CancellationToken,Task<byte[]>>? fixtureFetch=null){this.root=Path.GetFullPath(root);this.catalog=catalog;this.fixtureFetch=fixtureFetch;}
 static bool Allowed(Uri u)=>u.Scheme=="https"&&u.Host=="id5.res.netease.com"&&u.IsDefaultPort&&string.IsNullOrEmpty(u.UserInfo);
 public IReadOnlyList<Viewer3DCatalogEntry> Catalog(){
  Viewer3DService.Guard(catalog);using var doc=JsonDocument.Parse(File.ReadAllText(catalog));var list=new List<Viewer3DCatalogEntry>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var camp in new[]{"hunters","survivors"})foreach(var row in doc.RootElement.GetProperty(camp).EnumerateArray()){
   var name=(row.GetProperty("zy").GetString()??"").Trim(' ','"',(char)39,(char)0x201C,(char)0x201D,(char)0x2018,(char)0x2019);
   if(!Viewer3DService.SafeSegment(name)||!Uri.TryCreate(row.GetProperty("modelUrl").GetString(),UriKind.Absolute,out var url)||!Allowed(url)||!seen.Add(camp+"/"+name))throw new InvalidDataException("Catalog entry invalid.");
   list.Add(new(camp,name,url));
  }return list;
 }
 public (int TotalHunters,int TotalSurvivors,int DownloadedHunters,int DownloadedSurvivors) Counts(){var all=Catalog();return(all.Count(x=>x.Camp=="hunters"),all.Count(x=>x.Camp=="survivors"),all.Count(x=>x.Camp=="hunters"&&Present(x)),all.Count(x=>x.Camp=="survivors"&&Present(x)));}
 bool Present(Viewer3DCatalogEntry item){var path=Viewer3DService.Safe(root,item.Camp+"/"+item.Name+"/"+item.Name+".gltf");return File.Exists(path);}
 public async Task<Viewer3DDownloadProgress> DownloadAllAsync(IProgress<Viewer3DDownloadProgress>? progress=null,CancellationToken token=default){
  var entries=Catalog();int completed=0,already=0,failed=0;
  using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(5)};
  async Task<byte[]> Fetch(Uri uri,CancellationToken t){if(!Allowed(uri))throw new InvalidDataException("Only original model CDN allowed.");if(fixtureFetch is not null)return await fixtureFetch(uri,t);using var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,t);response.EnsureSuccessStatusCode();await using var stream=await response.Content.ReadAsStreamAsync(t);return await Viewer3DService.ReadBounded(stream,128*1024*1024,t);}
  await Parallel.ForEachAsync(entries,new ParallelOptions{MaxDegreeOfParallelism=10,CancellationToken=token},async (item,t)=>{
    try{if(Present(item)){Interlocked.Increment(ref already);return;}
      await DownloadOne(item,Fetch,t);Interlocked.Increment(ref completed);
    }catch(OperationCanceledException){throw;}catch(Exception){Interlocked.Increment(ref failed);}
    finally{progress?.Report(new(Volatile.Read(ref completed),entries.Count,Volatile.Read(ref already),Volatile.Read(ref failed),item.Name));}
  });
  return new(completed,entries.Count,already,failed,"");
 }
 async Task DownloadOne(Viewer3DCatalogEntry item,Func<Uri,CancellationToken,Task<byte[]>> fetch,CancellationToken token){
  var camp=Viewer3DService.Safe(root,item.Camp);Directory.CreateDirectory(camp);var final=Viewer3DService.Safe(camp,item.Name);
  var stage=Viewer3DService.Safe(camp,"stage-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
  try{
   var raw=await fetch(item.ModelUrl,token);
   var model=Viewer3DService.Safe(stage,item.Name+".gltf");
   if(raw.AsSpan().StartsWith("glTF"u8)){Viewer3DService.ValidateGlb(raw);}
   else{
    using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=128});if(!doc.RootElement.TryGetProperty("asset",out _))throw new InvalidDataException("Invalid glTF asset.");
    var copied=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=raw.Length;
    foreach(var group in new[]{"buffers","images"})if(doc.RootElement.TryGetProperty(group,out var a))foreach(var entry in a.EnumerateArray())if(entry.TryGetProperty("uri",out var u)&&u.GetString() is {} uri&&!uri.StartsWith("data:",StringComparison.Ordinal)){
      if(Uri.TryCreate(uri,UriKind.Absolute,out _)||uri.Contains('?')||uri.Contains('#'))throw new InvalidDataException("External model URI rejected.");
      string rel=Uri.UnescapeDataString(uri);var dest=Viewer3DService.Safe(stage,rel);if(!copied.Add(dest))continue;
      var bytes=await fetch(new Uri(item.ModelUrl,uri),token);total+=bytes.Length;if(total>512L*1024*1024)throw new InvalidDataException("Model download too large.");
      Viewer3DService.Atomic(dest,bytes);
    }
   }
   Viewer3DService.Atomic(model,raw);token.ThrowIfCancellationRequested();
   // A previous partial directory is not deleted; keep original data and report failed instead.
   if(Directory.Exists(final))throw new IOException("Existing model directory cannot be replaced safely.");
   Directory.Move(stage,final);
  }finally{if(Directory.Exists(stage)){Viewer3DService.Guard(stage);Directory.Delete(stage,true);}}
 }
}
