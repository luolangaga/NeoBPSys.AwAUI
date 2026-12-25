/* Static host adaptation of jefcrb/3DViewerIDVPlugin, 3b913d5.
 * Original project owner authorized this migration. Web frontend remains original. */
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Buffers.Binary;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Enums;
namespace neo_bpsys_wpf.Core.Services.Viewer3D;
public sealed record Viewer3DCharacter(string name,string modelPath,string modelFile,bool hasModel,bool isPicking=false);
public sealed record Viewer3DTeamColors(string? home,string? away,string? currentSur,string? currentHun);
public sealed record Viewer3DPicks(Viewer3DCharacter hunter,IReadOnlyList<Viewer3DCharacter> survivors,Viewer3DTeamColors? teams=null);
[JsonSerializable(typeof(Viewer3DPicks))]
[JsonSerializable(typeof(Viewer3DCharacter))]
[JsonSourceGenerationOptions(GenerationMode=JsonSourceGenerationMode.Metadata)]
internal partial class Viewer3DJsonContext:JsonSerializerContext {}
public sealed class Viewer3DService:IAsyncDisposable
{
 readonly string assets,data;readonly object gate=new();readonly HashSet<Task> requests=[];
 readonly SemaphoreSlim throttle=new(16);HttpListener? listener;CancellationTokenSource? stop; Task? accept;
 string picks=JsonSerializer.Serialize(new Viewer3DPicks(new("No Hunter Selected","","",false),Enumerable.Repeat(new Viewer3DCharacter("","","",false),4).ToArray()),Viewer3DJsonContext.Default.Viewer3DPicks);
 public bool Running=>listener?.IsListening==true;
 public int Port{get;private set;}=9090;
 public Uri? Address=>Running?new Uri($"http://localhost:{Port}/"):null;
 public Uri? EditorAddress=>Address is {} url?new Uri(url,"?dev=true"):null;
 public string DataRoot=>data;
 public string CatalogPath=>Path.Combine(Path.GetDirectoryName(assets)!,"characters_catalog.json");
 public Viewer3DService(string assetRoot,string dataRoot){assets=Path.GetFullPath(assetRoot);data=Path.GetFullPath(dataRoot);if(assets.Equals(data,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Assets and writable data must differ.");}
 public int ReadPort(){try{var p=Safe(data,"Settings.json");if(File.Exists(p)){using var doc=JsonDocument.Parse(File.ReadAllText(p));if(doc.RootElement.TryGetProperty("WebServerPort",out var value)&&value.TryGetInt32(out var port)&&port is >=1024 and <=65535)return port;}}catch(IOException){}catch(JsonException){}return 9090;}
 public void SavePort(int port){if(port is <1024 or >65535)throw new ArgumentOutOfRangeException(nameof(port));Atomic(Safe(data,"Settings.json"),Encoding.UTF8.GetBytes($"{{\"WebServerPort\":{port}}}"));}
 public void Start(int port){
  if(Running)throw new InvalidOperationException("Already running.");if(port is <1024 or >65535)throw new ArgumentOutOfRangeException(nameof(port));if(!File.Exists(Safe(assets,"scene.html")))throw new FileNotFoundException("Original 3D frontend missing.");
  var next=new HttpListener();next.Prefixes.Add($"http://localhost:{port}/");try{next.Start();SavePort(port);Port=port;listener=next;stop=new();accept=Loop(next,stop.Token);}catch{next.Close();throw;}
 }
 public async Task StopAsync(){var old=listener;var token=stop;var task=accept;listener=null;stop=null;accept=null;
  token?.Cancel();old?.Close();if(task is not null)try{await task.ConfigureAwait(false);}catch(OperationCanceledException){}catch(HttpListenerException){}
  Task[] pending;lock(gate)pending=requests.ToArray();if(pending.Length>0)try{await Task.WhenAll(pending).ConfigureAwait(false);}catch{}token?.Dispose();
 }
 public void UpdatePicks(Game? game,GameGuidanceRuntimeSnapshot? guidance=null){
   bool Picking(GameAction action,int slot=0)=>guidance is {IsStarted:true}&&guidance.CurrentAction==action&&(action==GameAction.PickHun||guidance.CurrentIndexes.Contains(slot));
   Viewer3DCharacter Make(Character? c,string type,bool hunter=false,int slot=0){
    var picking=Picking(hunter?GameAction.PickHun:GameAction.PickSur,slot);
    if(c is null||string.IsNullOrEmpty(c.Name))return new(hunter?"No Hunter Selected":"","","",false,picking);
    var name=Path.GetFileNameWithoutExtension(c.ImageFileName);if(!SafeSegment(name))return new(c.Name,"","",false,picking);
    var file=Safe(data,$"{type}/{name}/{name}.gltf");if(!File.Exists(file))return new(c.Name,"","",false,picking);
    var path=$"/{type}/{Uri.EscapeDataString(name)}/";return new(c.Name,path,Uri.EscapeDataString(name)+".gltf",true,picking);
   }
   static string? Color(Team? team)=>team?.ColorHex is {Length:9} color?"#"+color[3..]:team?.ColorHex;
   var survivors=Enumerable.Range(0,4).Select(i=>Make(game?.SurPlayerList is {} players&&i<players.Count?players[i].Character:null,"survivors",false,i)).ToArray();
   var sur=game?.SurTeam;var hun=game?.HunTeam;
   Team? home=sur?.TeamType==TeamType.HomeTeam?sur:hun?.TeamType==TeamType.HomeTeam?hun:null;
   Team? away=sur?.TeamType==TeamType.AwayTeam?sur:hun?.TeamType==TeamType.AwayTeam?hun:null;
   var next=JsonSerializer.Serialize(new Viewer3DPicks(Make(game?.HunPlayer?.Character,"hunters",true),survivors,new(Color(home),Color(away),Color(sur),Color(hun))),Viewer3DJsonContext.Default.Viewer3DPicks);
   Volatile.Write(ref picks,next);
 }
 async Task Loop(HttpListener server,CancellationToken token){
  while(!token.IsCancellationRequested){HttpListenerContext context;try{context=await server.GetContextAsync().WaitAsync(token).ConfigureAwait(false);}catch(Exception ex)when(ex is OperationCanceledException or HttpListenerException or ObjectDisposedException){break;}
   if(!throttle.Wait(0)){context.Response.StatusCode=503;context.Response.Close();continue;}
   var running=GuardedHandle(context,token);lock(gate)requests.Add(running);_=running.ContinueWith(t=>{lock(gate)requests.Remove(t);},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
  }
 }
 async Task GuardedHandle(HttpListenerContext ctx,CancellationToken token){try{await Handle(ctx,token);}finally{throttle.Release();}}
 async Task Handle(HttpListenerContext ctx,CancellationToken token){
  var req=ctx.Request;var res=ctx.Response;
  try{
   if(req.RemoteEndPoint?.Address is not {} remote||!IPAddress.IsLoopback(remote)||req.Url?.Host!="localhost"){res.StatusCode=403;return;}
   res.Headers["X-Content-Type-Options"]="nosniff";res.Headers["Cache-Control"]="no-store";
   res.Headers["Cross-Origin-Resource-Policy"]="same-origin";
   var path=Uri.UnescapeDataString(req.Url.AbsolutePath);if(path=="/api/characters"&&req.HttpMethod=="GET"){await SendJson(res,Volatile.Read(ref picks),token);return;}
   var scene=Scene(req.QueryString["scene"]);
   if(path.StartsWith("/api/scenes/",StringComparison.Ordinal)){await HandleAsset(req,res,path,token);return;}
   var config=path switch{"/api/settings"=>scene=="scene1"?"viewer_settings.json":$"scenes/{scene}/settings.json","/api/keyframe-animations"=>"keyframe_animations.json","/api/theatre"=>"theatre_state.json",_=>null};
   if(config is not null){var destination=Safe(data,config);
    if(req.HttpMethod=="GET"){if(File.Exists(destination)){await Serve(res,destination,token);return;}if(path=="/api/settings"&&scene=="scene1"){await Serve(res,Safe(assets,"viewer_settings.default.json"),token);return;}await SendJson(res,"{}",token);return;}
    if(req.HttpMethod=="POST"){
     if(!string.Equals(req.Headers["Origin"],$"http://localhost:{Port}",StringComparison.OrdinalIgnoreCase)||!string.Equals(req.ContentType?.Split(';')[0],"application/json",StringComparison.OrdinalIgnoreCase)){res.StatusCode=403;return;}
     var body=await ReadBounded(req.InputStream,16*1024*1024,token);ValidateJson(body);Atomic(destination,body);await SendJson(res,"{\"success\":true}",token);return;
    }
   }
   if(req.HttpMethod!="GET"&&req.HttpMethod!="HEAD"){res.StatusCode=405;return;}
   var rel=path.TrimStart('/');if(rel.Length==0)rel="scene.html";
   if(rel.StartsWith("api/",StringComparison.OrdinalIgnoreCase)){res.StatusCode=404;return;}
   string? file=null;
   if(rel.Equals("assets/scene.glb",StringComparison.OrdinalIgnoreCase)||rel.StartsWith("hunters/",StringComparison.Ordinal)||rel.StartsWith("survivors/",StringComparison.Ordinal))
   {var writable=Safe(data,rel);if(File.Exists(writable))file=writable;}
   else if(rel.StartsWith("scenes/",StringComparison.Ordinal)){
    var segments=rel.Split('/');
    if(segments.Length>=3){var sceneId=Scene(segments[1]);if(segments.Length==3&&segments[2]=="scene.glb"){
      var sc=Safe(data,sceneId=="scene1"?"assets/scene.glb":$"scenes/{sceneId}/scene.glb");file=File.Exists(sc)?sc:sceneId=="scene1"?Safe(assets,"assets/scene.default.glb"):null;
    }else if(segments.Length==3&&segments[2]=="settings.json"){
      var sc=Safe(data,sceneId=="scene1"?"viewer_settings.json":$"scenes/{sceneId}/settings.json");file=File.Exists(sc)?sc:sceneId=="scene1"?Safe(assets,"viewer_settings.default.json"):null;
    }else if(segments.Length==4&&segments[2]=="assets"&&ModelExtension(segments[3])){var sc=Safe(data,$"scenes/{sceneId}/assets/{segments[3]}");if(File.Exists(sc))file=sc;}
   }
   }else if(rel=="custom_scales.json"){var writable=Safe(data,rel);file=File.Exists(writable)?writable:Safe(assets,rel);}
   else file=Safe(assets,rel);
   if(file==null||!File.Exists(file)||Mime(file)==null){res.StatusCode=404;return;}
   await Serve(res,file,token,req.HttpMethod=="HEAD");
  }
  catch(OperationCanceledException){}catch(InvalidDataException){res.StatusCode=400;}catch(ArgumentException){res.StatusCode=400;}catch(JsonException){res.StatusCode=400;}catch(IOException){try{res.StatusCode=500;}catch{}}catch(HttpListenerException){}catch(ObjectDisposedException){}
  finally{try{res.Close();}catch{}}
 }
 static string Scene(string? s){if(string.IsNullOrEmpty(s)||s=="default")return "scene1";if(s.Length>64||s is "." or ".."||s.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not '.' and not '_' and not '-'))throw new InvalidDataException("Invalid scene ID.");return s;}
 static bool ModelExtension(string f)=>Path.GetExtension(f).ToLowerInvariant() is ".glb" or ".gltf";
 async Task HandleAsset(HttpListenerRequest req,HttpListenerResponse res,string path,CancellationToken token){
  var seg=path.Split('/');if(seg.Length is <5 or >6||seg[4]!="assets"){res.StatusCode=404;return;}
  string scene=Scene(seg[3]);if(req.Headers["Origin"]!=$"http://localhost:{Port}"){res.StatusCode=403;return;}
  if(req.HttpMethod=="POST"&&seg.Length==5&&req.ContentType=="application/octet-stream"){
   var original=Uri.UnescapeDataString(req.Headers["X-Asset-Name"]??"");if(!SafeSegment(original)||!ModelExtension(original)){res.StatusCode=400;return;}
   var bytes=await ReadBounded(req.InputStream,256*1024*1024,token);var ext=Path.GetExtension(original).ToLowerInvariant();if(ext==".glb")ValidateGlb(bytes);else{
    ValidateJson(bytes);using var doc=JsonDocument.Parse(bytes);foreach(var key in new[]{"buffers","images"})if(doc.RootElement.TryGetProperty(key,out var a))foreach(var x in a.EnumerateArray())if(x.TryGetProperty("uri",out var u)&&u.GetString() is {} uri&&!uri.StartsWith("data:",StringComparison.Ordinal))throw new InvalidDataException("One-file GLTF assets must contain embedded data.");
   }
   var id=Guid.NewGuid().ToString("N");var filename=id+ext;Atomic(Safe(data,$"scenes/{scene}/assets/{filename}"),bytes);
   var result=new System.Text.Json.Nodes.JsonObject{["id"]=id,["filename"]=filename,["originalName"]=Uri.EscapeDataString(original)};
   await SendJson(res,result.ToJsonString(),token);return;
  }
  if(req.HttpMethod=="DELETE"&&seg.Length==6&&SafeSegment(seg[5])&&ModelExtension(seg[5])){
    var file=Safe(data,$"scenes/{scene}/assets/{seg[5]}");if(File.Exists(file))File.Delete(file);await SendJson(res,"{\"success\":true}",token);return;
  }res.StatusCode=405;
 }
 static async Task SendJson(HttpListenerResponse res,string json,CancellationToken token){var bytes=Encoding.UTF8.GetBytes(json);res.ContentType="application/json; charset=utf-8";res.ContentLength64=bytes.Length;await res.OutputStream.WriteAsync(bytes,token);}
 static async Task Serve(HttpListenerResponse res,string file,CancellationToken token,bool head=false){
  Guard(file);await using var stream=File.OpenRead(file);res.ContentType=Mime(file)??"application/octet-stream";res.ContentLength64=stream.Length;if(!head)await stream.CopyToAsync(res.OutputStream,65536,token);
 }
 static string? Mime(string file)=>Path.GetExtension(file).ToLowerInvariant() switch {".html"=>"text/html; charset=utf-8",".js"=>"text/javascript; charset=utf-8",".css"=>"text/css; charset=utf-8",".json"=>"application/json",".png"=>"image/png",".jpg" or ".jpeg"=>"image/jpeg",".svg"=>"image/svg+xml",".glb"=>"model/gltf-binary",".gltf"=>"model/gltf+json",".bin"=>"application/octet-stream",".webp"=>"image/webp",".txt"=>"text/plain; charset=utf-8",_=>null};
 public async Task ImportSceneAsync(string file,CancellationToken token=default){if(!Path.GetExtension(file).Equals(".glb",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Only GLB scenes are supported.");var bytes=await ReadFileBounded(file,256*1024*1024,token);ValidateGlb(bytes);Atomic(Safe(data,"assets/scene.glb"),bytes);}
 public async Task ExportSceneAsync(string file,CancellationToken token=default){var src=Safe(data,"assets/scene.glb");if(!File.Exists(src))src=Safe(assets,"assets/scene.default.glb");var bytes=await ReadFileBounded(src,256*1024*1024,token);ValidateGlb(bytes);Atomic(file,bytes);}
 public async Task ImportSettingsAsync(string file,CancellationToken token=default){var bytes=await ReadFileBounded(file,16*1024*1024,token);ValidateJson(bytes);Atomic(Safe(data,"viewer_settings.json"),bytes);}
 public async Task ExportSettingsAsync(string file,CancellationToken token=default){var src=Safe(data,"viewer_settings.json");if(!File.Exists(src))src=Safe(assets,"viewer_settings.default.json");var bytes=await ReadFileBounded(src,16*1024*1024,token);ValidateJson(bytes);Atomic(file,bytes);}
 public void UseDefaultScene(){var path=Safe(data,"assets/scene.glb");if(File.Exists(path))File.Delete(path);}
 public static void ValidateGlb(byte[] b){if(b.Length<20||BinaryPrimitives.ReadUInt32LittleEndian(b)!=0x46546C67||BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4))!=2||BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(8))!=(uint)b.Length)throw new InvalidDataException("Invalid glTF 2.0 GLB.");int len=checked((int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(12)));if(len<2||len>b.Length-20||BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(16))!=0x4E4F534A)throw new InvalidDataException("Invalid GLB JSON chunk.");using var j=JsonDocument.Parse(b.AsMemory(20,len));if(!j.RootElement.TryGetProperty("asset",out _))throw new InvalidDataException("Missing glTF asset.");foreach(var key in new[]{"buffers","images"})if(j.RootElement.TryGetProperty(key,out var entries))foreach(var item in entries.EnumerateArray())if(item.TryGetProperty("uri",out var u)&&u.GetString() is {} uri&&!uri.StartsWith("data:",StringComparison.Ordinal))throw new InvalidDataException("GLB must contain its own resources.");}
 internal static void ValidateJson(byte[] bytes){using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=128});if(doc.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))throw new InvalidDataException("Expected JSON object or array.");}
 internal static async Task<byte[]> ReadFileBounded(string file,int max,CancellationToken token){Guard(file);await using var stream=File.OpenRead(file);return await ReadBounded(stream,max,token);}
 internal static async Task<byte[]> ReadBounded(Stream stream,int max,CancellationToken token){using var m=new MemoryStream();byte[] buffer=new byte[65536];while(true){int n=await stream.ReadAsync(buffer,token);if(n==0)break;if(m.Length+n>max)throw new InvalidDataException("File exceeds size limit.");m.Write(buffer,0,n);}return m.ToArray();}
 internal static bool SafeSegment(string s)=>s.Length is >0 and <200&&s is not "." and not ".."&&!s.EndsWith('.')&&!s.EndsWith(' ')&&!s.Any(c=>char.IsControl(c)||c is '/' or '\\' or ':' or '<' or '>' or '"' or '|' or '*' or '?');
 internal static string Safe(string root,string rel){if(Path.IsPathRooted(rel)||rel.Split('/','\\').Any(s=>!SafeSegment(s)))throw new InvalidDataException("Unsafe relative path.");var p=Path.GetFullPath(Path.Combine(root,rel));if(!p.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unsafe relative path.");Guard(p);return p;}
 internal static void Guard(string p){for(string? current=Path.GetFullPath(p);current is not null;current=Path.GetDirectoryName(current)){if((File.Exists(current)||Directory.Exists(current))&&(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Reparse path rejected.");}}
 internal static void Atomic(string file,byte[] bytes){Guard(file);Directory.CreateDirectory(Path.GetDirectoryName(file)!);var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(tmp,bytes);File.Move(tmp,file,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
 public async ValueTask DisposeAsync(){await StopAsync();throttle.Dispose();}
}
