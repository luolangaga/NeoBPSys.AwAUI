using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Buffers.Binary;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Services.Viewer3D;
int checks=0;void Check(bool ok,string title){if(!ok)throw new Exception(title);Console.WriteLine("PASS "+title);checks++;}
var assets=Path.Combine(AppContext.BaseDirectory,"Viewer3D","wwwroot");
var root=Path.Combine(Path.GetTempPath(),"NeoViewer3DProof-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
var s=new Viewer3DService(assets,Path.Combine(root,"writable"));
int Port(){using var l=new TcpListener(IPAddress.Loopback,0);l.Start();return ((IPEndPoint)l.LocalEndpoint).Port;}
int port=Port();s.Start(port);
Check(s.Running&&s.Address!=null,"loopback NativeAOT service running");
var client=new HttpClient(new SocketsHttpHandler{UseProxy=false}){BaseAddress=s.Address};
var html=await client.GetStringAsync("/");Check(html.Contains("./vendor/three/build/three.module.js")&&!html.Contains("cdn.jsdelivr.net"),"real original HTML offline module import");
Check((await client.GetStringAsync("/js/editor/animationsPanel.js")).Contains("registry"),"real original animation editor served");
Check((await client.GetStringAsync("/vendor/three/build/three.module.js")).Contains("WebGLRenderer"),"real MIT Three renderer served");
var scene=await client.GetByteArrayAsync("/scenes/scene1/scene.glb");Viewer3DService.ValidateGlb(scene);Check(scene.SequenceEqual(File.ReadAllBytes(Path.Combine(assets,"assets","scene.default.glb"))),"actual original default GLB preserved and served");
var nativeScene=Path.Combine(root,"scene.glb");File.WriteAllBytes(nativeScene,scene);
await s.ImportSceneAsync(nativeScene);Check((await client.GetByteArrayAsync("/scenes/scene1/scene.glb")).SequenceEqual(scene),"scene import actual GLB");
var export=Path.Combine(root,"export.glb");await s.ExportSceneAsync(export);Check(File.ReadAllBytes(export).SequenceEqual(scene),"scene export actual GLB");
s.UseDefaultScene();Check((await client.GetByteArrayAsync("/scenes/scene1/scene.glb")).SequenceEqual(scene),"restore original default scene");
var game=new Game(new Team(Camp.Sur,TeamType.HomeTeam),new Team(Camp.Hun,TeamType.AwayTeam),GameProgress.Free);
game.HunPlayer.Character=new Character("Fixture Hunter",Camp.Hun,"Fixture.png");var model=Path.Combine(s.DataRoot,"hunters","Fixture","Fixture.gltf");Directory.CreateDirectory(Path.GetDirectoryName(model)!);File.WriteAllBytes(model,scene);
s.UpdatePicks(game);
using(var doc=JsonDocument.Parse(await client.GetStringAsync("/api/characters"))){var h=doc.RootElement.GetProperty("hunter");Check(h.GetProperty("hasModel").GetBoolean()&&h.GetProperty("name").GetString()=="Fixture Hunter"&&doc.RootElement.GetProperty("survivors").GetArrayLength()==4,"real Game.Character pick maps to original matching five slot contract");}
Check((await client.GetByteArrayAsync("/hunters/Fixture/Fixture.gltf")).SequenceEqual(scene),"actual picked GLB-as-GLTF resource served");
s.UpdatePicks(game,new(true,4,GameAction.PickSur,new[]{0,2},60,[]));
using(var doc=JsonDocument.Parse(await client.GetStringAsync("/api/characters"))){var slots=doc.RootElement.GetProperty("survivors");var teams=doc.RootElement.GetProperty("teams");Check(slots[0].GetProperty("isPicking").GetBoolean()&&!slots[1].GetProperty("isPicking").GetBoolean()&&slots[2].GetProperty("isPicking").GetBoolean(),"actual guidance slot indexes drive original picking triggers");Check(teams.GetProperty("home").GetString()=="#337FB9"&&teams.GetProperty("away").GetString()=="#E34341","actual team's ARGB colors map to browser team-color binding");}
game.HunPlayer.Character=new Character(Camp.Hun);s.UpdatePicks(game);
using(var doc=JsonDocument.Parse(await client.GetStringAsync("/api/characters")))Check(!doc.RootElement.GetProperty("hunter").GetProperty("hasModel").GetBoolean(),"clear pick updates browser state");
HttpRequestMessage Req(string path,HttpMethod method,HttpContent? body=null,bool same=true){var r=new HttpRequestMessage(method,path){Content=body};if(same)r.Headers.Add("Origin",$"http://localhost:{port}");return r;}
var payload="{\"editor\":{\"lights\":[{\"id\":\"fixture\",\"intensity\":0.8}],\"camera\":[1,2,3]},\"customKey\":17}";
using(var r=Req("/api/settings?scene=scene2",HttpMethod.Post,new StringContent(payload,Encoding.UTF8,"application/json")))Check((await client.SendAsync(r)).IsSuccessStatusCode,"per-scene editor settings POST");
Check(await client.GetStringAsync("/scenes/scene2/settings.json")==payload,"per-scene settings persist exactly");
using(var r=Req("/api/settings",HttpMethod.Post,new StringContent("{}",Encoding.UTF8,"application/json"),false))Check((await client.SendAsync(r)).StatusCode==HttpStatusCode.Forbidden,"cross-origin write rejected");
using(var r=Req("/api/keyframe-animations",HttpMethod.Post,new StringContent("{\"animations\":[1]}",Encoding.UTF8,"application/json")))Check((await client.SendAsync(r)).IsSuccessStatusCode,"original keyframe route write");
Check((await client.GetStringAsync("/api/keyframe-animations")).Contains("animations"),"original keyframe route read");
using(var r=Req("/api/theatre",HttpMethod.Post,new StringContent("{\"state\":1}",Encoding.UTF8,"application/json")))Check((await client.SendAsync(r)).IsSuccessStatusCode,"original theatre route write");
var fileBody=new ByteArrayContent(scene);fileBody.Headers.ContentType=new("application/octet-stream");using(var r=Req("/api/scenes/scene1/assets",HttpMethod.Post,fileBody)){r.Headers.Add("X-Asset-Name","synthetic.glb");using var response=await client.SendAsync(r);Check(response.IsSuccessStatusCode,"original latest asset upload protocol");using var j=JsonDocument.Parse(await response.Content.ReadAsStringAsync());var filename=j.RootElement.GetProperty("filename").GetString()!;Check((await client.GetByteArrayAsync("/scenes/scene1/assets/"+filename)).SequenceEqual(scene),"new per-scene asset byte parity");using var del=Req("/api/scenes/scene1/assets/"+filename,HttpMethod.Delete);Check((await client.SendAsync(del)).IsSuccessStatusCode,"original asset delete protocol");Check((await client.GetAsync("/scenes/scene1/assets/"+filename)).StatusCode==HttpStatusCode.NotFound,"removed asset unavailable");}
var bad=await client.GetAsync("/%2e%2e/%2e%2e/Settings.json");Check(bad.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound,"root escape cannot read settings/other files");
var catalog=new Viewer3DDownloader(s.DataRoot,s.CatalogPath);var counts=catalog.Counts();Check(counts.TotalHunters>20&&counts.TotalSurvivors>20,"actual original dynamic catalog is parsed");
var fixtureCatalog=Path.Combine(root,"catalog.json");File.WriteAllText(fixtureCatalog,"{\"hunters\":[{\"zy\":\"FixtureNew\",\"modelUrl\":\"https://id5.res.netease.com/test/model.gltf\"}],\"survivors\":[{\"zy\":\"Bad\",\"modelUrl\":\"https://id5.res.netease.com/test/bad.gltf\"}]}");
var downloader=new Viewer3DDownloader(s.DataRoot,fixtureCatalog,(uri,t)=>Task.FromResult(uri.AbsolutePath.Contains("bad")?Encoding.UTF8.GetBytes("{\"asset\":{},\"buffers\":[{\"uri\":\"../outside.bin\"}]}"):scene));
var downloaded=await downloader.DownloadAllAsync();Check(downloaded.Completed==1&&downloaded.Failed==1&&downloader.Counts().DownloadedHunters==1,"download validates and commits complete GLB, rejects traversal");
Check(!Directory.EnumerateDirectories(Path.Combine(s.DataRoot,"survivors"),"stage-*").Any(),"failed model leaves no partial staging");
if(args.Contains("--serve")){Console.WriteLine("READY "+s.Address);File.WriteAllText(Path.Combine(root,"port.txt"),port.ToString());await Task.Delay(TimeSpan.FromSeconds(120));}
await s.DisposeAsync();try{await client.GetAsync("/");throw new Exception("listener remained");}catch(HttpRequestException){Check(true,"disable/dispose closes actual port");}
var reopened=new Viewer3DService(assets,s.DataRoot);reopened.Start(port);
Check((await client.GetStringAsync("/")).Contains("3DViewerIDV"),"restart rebinds identical port and existing browser address");
Check(await client.GetStringAsync("/scenes/scene2/settings.json")==payload,"restart preserves per-scene editor data");
await reopened.StopAsync();try{await client.GetAsync("/");throw new Exception("listener remained");}catch(HttpRequestException){Check(true,"manual stop invalidates old browser endpoint");}
reopened.Start(port);Check((await client.GetByteArrayAsync("/scenes/scene1/scene.glb")).SequenceEqual(scene),"manual restart on same instance serves original GLB");
await reopened.DisposeAsync();
Console.WriteLine($"VIEWER3D_RESULT {checks}/{checks}");Console.WriteLine("FIXTURE_ROOT "+root);
