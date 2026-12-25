using System.Text.Json;
using System.Text;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Net;
using System.Net.Sockets;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.Core.Services.Viewer3D;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core;
int n=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);n++;}
var root=Path.Combine(Path.GetTempPath(),"NeoViewerLegacy-"+Guid.NewGuid().ToString("N"));
(string D,string O,string N,string P) Paths(string name)=>(Path.Combine(root,name,"oldData"),Path.Combine(root,name,"oldOut"),Path.Combine(root,name,"newData"),Path.Combine(root,name,"newOut"));
void Write(string path,string txt){Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,txt);}
void WriteBytes(string path,byte[] bytes){Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllBytes(path,bytes);}
string H(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
string Old((string D,string O,string N,string P)p,string rel)=>Path.Combine(p.D,"Plugins","3DViewerIDV",rel);
string New((string D,string O,string N,string P)p,string rel)=>Path.Combine(p.N,"PluginConfigs","3DViewerIDV","wwwroot",rel);
byte[] Glb(string name){var str=Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\"},\"extras\":{\"name\":\""+name+"\"}}");int len=(str.Length+3)&~3;var b=new byte[20+len];"glTF"u8.CopyTo(b);BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4),2);BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8),(uint)b.Length);BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12),(uint)len);BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16),0x4E4F534A);b.AsSpan(20).Fill(32);str.CopyTo(b,20);return b;}
void Seed((string D,string O,string N,string P)p){
 Write(Path.Combine(p.D,"Config.json"),GameJson.WriteSettings(new Settings()));
 Write(Path.Combine(p.D,"PluginStatus.json"),"{\"PluginEnabledStatus\":{\"3DViewerIDV\":false}}");
 Write(Old(p,"Settings.json"),"{\"WebServerPort\":18909}");
 Write(Old(p,"wwwroot/viewer_settings.json"),"{\"older\":true}");
 Write(Old(p,"wwwroot/scenes/scene1/settings.json"),"{\"newer\":true}");
 Write(Old(p,"wwwroot/scenes/default/settings.json"),"{\"alias\":true}");
 Write(Old(p,"wwwroot/scenes/another/settings.json"),"{\"otherScene\":true}");
 Write(Old(p,"wwwroot/keyframe_animations.json"),"{\"keyframes\":[1,2,3]}");
 Write(Old(p,"wwwroot/theatre_state.json"),"{\"theatre\":true}");
 Write(Old(p,"wwwroot/custom_scales.json"),"{\"Fixture\":1.7}");
 WriteBytes(Old(p,"wwwroot/assets/scene.glb"),Glb("old"));
 WriteBytes(Old(p,"wwwroot/scenes/scene1/scene.glb"),Glb("current"));
 WriteBytes(Old(p,"wwwroot/scenes/scene1/assets/fixture.glb"),Glb("asset"));
 Write(Old(p,"wwwroot/hunters/Fixture/Fixture.gltf"),"{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"uri\":\"nested/mesh.bin\"}]}");
 WriteBytes(Old(p,"wwwroot/hunters/Fixture/nested/mesh.bin"),new byte[]{1,2,3,4});
 Write(Old(p,"wwwroot/survivors/Bad/Bad.gltf"),"{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"uri\":\"../../escape.bin\"}]}");
 Write(Old(p,"wwwroot/hunters/Fixture/evil.js"),"not executable");
 Write(Old(p,"wwwroot/index.html"),"not allowed");
 Write(Old(p,"neo-bpsys-wpf.3DViewerIDV.dll"),"never load");
}
LegacyUserDataMigrationService Service((string D,string O,string N,string P)p)=>new(p.D,p.O,p.N,p.P);
var a=Paths("accept");Seed(a);var original=H(Old(a,"wwwroot/scenes/scene1/scene.glb"));
using(var f=new FileStream(Old(a,"Settings.json"),FileMode.Open,FileAccess.Read,FileShare.None)){
 Check(Service(a).Detect().Categories.Any(x=>x.Contains("3DViewerIDV"))&&!Directory.Exists(a.N),"existence-only detection with old port exclusively locked");
 Check((await Service(a).MigrateAsync(false)).Status==LegacyUserDataMigrationStatus.Declined&&!Directory.Exists(a.N),"decline no copy");
}
var result=await Service(a).MigrateAsync(true);Check(result.Status==LegacyUserDataMigrationStatus.Completed,"accepted 3D transaction completed");
Check(H(Old(a,"wwwroot/scenes/scene1/scene.glb"))==original,"old selected scene byte unchanged");
Check(File.ReadAllText(New(a,"viewer_settings.json")).Contains("newer")&&H(New(a,"assets/scene.glb"))==original,"valid scene1 overrides old/default mirrors");
Check(File.ReadAllText(New(a,"scenes/another/settings.json")).Contains("otherScene")&&H(New(a,"scenes/scene1/assets/fixture.glb"))==H(Old(a,"wwwroot/scenes/scene1/assets/fixture.glb")),"additional scene and asset path/hash preserved");
Check(H(New(a,"hunters/Fixture/nested/mesh.bin"))==H(Old(a,"wwwroot/hunters/Fixture/nested/mesh.bin"))&&H(New(a,"hunters/Fixture/Fixture.gltf"))==H(Old(a,"wwwroot/hunters/Fixture/Fixture.gltf")),"original nested glTF and buffer bytes preserved");
Check(!File.Exists(New(a,"survivors/Bad/Bad.gltf"))&&!File.Exists(New(a,"hunters/Fixture/evil.js"))&&!File.Exists(New(a,"index.html"))&&!File.Exists(New(a,"neo-bpsys-wpf.3DViewerIDV.dll")),"unsafe glTF and executable/script excluded from active data");
Check(File.Exists(Path.Combine(a.N,"LegacyUserMigration","Originals","Plugins","3DViewerIDV","wwwroot","survivors","Bad","Bad.gltf")),"incompatible model retained original");
using(var c=JsonDocument.Parse(File.ReadAllText(Path.Combine(a.N,"Settings.json"))))Check(c.RootElement.GetProperty("ExtensionViewer3DEnabled").ValueKind==JsonValueKind.False,"actual old plug-in disabled status mapped");
var assets=Path.Combine(root,"synthetic-assets");Write(Path.Combine(assets,"scene.html"),"<html>Fixture</html>");Write(Path.Combine(assets,"custom_scales.json"),"{}");Write(Path.Combine(assets,"viewer_settings.default.json"),"{}");WriteBytes(Path.Combine(assets,"assets","scene.default.glb"),Glb("default"));
await using(var viewer=new Viewer3DService(assets,Path.GetDirectoryName(New(a,"Settings.json"))!)){
 Check(viewer.ReadPort()==18909,"actual service reads migrated old WebServerPort");
 using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();viewer.Start(port);
 using var http=new HttpClient(new SocketsHttpHandler{UseProxy=false}){BaseAddress=viewer.Address};
 Check((await http.GetByteArrayAsync("/scenes/scene1/scene.glb")).SequenceEqual(Glb("current")),"actual service reads migrated preferred scene");
 Check((await http.GetStringAsync("/custom_scales.json")).Contains("1.7")&&(await http.GetStringAsync("/api/theatre")).Contains("theatre")&&(await http.GetStringAsync("/api/keyframe-animations")).Contains("keyframes"),"actual service uses preserved scales/theatre/keyframes");
}
var conflict=Paths("conflict");Seed(conflict);Write(New(conflict,"viewer_settings.json"),"{\"newApp\":true}");var cRes=await Service(conflict).MigrateAsync(true);
Check(cRes.Status==LegacyUserDataMigrationStatus.Completed&&File.ReadAllText(New(conflict,"viewer_settings.json")).Contains("newApp")&&cRes.Conflicts.Any(x=>x.EndsWith("viewer_settings.json")),"existing new 3D settings preserved via ordinary conflict transaction");
var cancel=Paths("cancel");Seed(cancel);using(var t=new CancellationTokenSource()){
 var r=await Service(cancel).MigrateAsync(true,new Inline<LegacyUserDataMigrationProgress>(x=>{if(x.Phase==LegacyUserDataMigrationPhase.Committing)t.Cancel();}),t.Token);
 Check(r.Status==LegacyUserDataMigrationStatus.Cancelled&&!File.Exists(New(cancel,"Settings.json"))&&!File.Exists(Path.Combine(cancel.N,"LegacyUserMigration","completed.json")),"3D transaction cancels and rolls back");
}
Check((await Service(cancel).MigrateAsync(true)).Status==LegacyUserDataMigrationStatus.Completed&&File.Exists(New(cancel,"Settings.json")),"3D retry imports safely");
var links=Paths("links");Seed(links);var outside=Path.Combine(root,"outside");Write(Path.Combine(outside,"outside.gltf"),"{}");bool linked=false;try{Directory.CreateSymbolicLink(Old(links,"wwwroot/hunters/outside"),outside);linked=true;}catch(IOException){}catch(UnauthorizedAccessException){}
var linkResult=await Service(links).MigrateAsync(true);Check(linkResult.Status==LegacyUserDataMigrationStatus.Completed&&(!linked||!File.Exists(New(links,"hunters/outside/outside.gltf"))),"3D link omitted from actual copy");
Console.WriteLine($"VIEWER3D_LEGACY_RESULT {n}/{n}; reparse fixture active={linked}");
sealed class Inline<T>(Action<T> a):IProgress<T>{public void Report(T x)=>a(x);}
