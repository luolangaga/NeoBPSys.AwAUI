using System.Text.Json;
using System.Security.Cryptography;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services;
using NeoBPSys.AwAUI.Frontend;
int count=0;
void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);count++;}
var baseRoot=Path.Combine(AppContext.BaseDirectory,"proof-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(baseRoot);
var templates=Path.Combine(AppContext.BaseDirectory,"templates");
(string D,string O,string N,string P) Paths(string name){
 var p=Path.Combine(baseRoot,name);
 return(Path.Combine(p,"legacyData"),Path.Combine(p,"legacyOutput"),Path.Combine(p,"newData"),Path.Combine(p,"newOutput"));
}
void Write(string p,string text){Directory.CreateDirectory(Path.GetDirectoryName(p)!);File.WriteAllText(p,text);}
string Hash(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
LegacyUserDataMigrationService Service((string D,string O,string N,string P) p)=>new(p.D,p.O,p.N,p.P){TemplateDirectory=templates,ValidateFrontedPackage=path=>{_=FrontedPackage.LoadDirectory(path);}};
void Seed((string D,string O,string N,string P) p,bool package=true){
 Directory.CreateDirectory(p.D);Directory.CreateDirectory(p.O);
 Write(Path.Combine(p.D,"Config.json"),GameJson.WriteSettings(new Settings{IsClassicMode=true,IsRecordGlobalBan=false,GameStateSaveDirectory=Path.Combine(p.O,"GameInfoOutput"),IsGameStateSaveDirectoryPromptSuppressed=true}));
 Write(Path.Combine(p.D,"PluginStatus.json"),"""{"PluginEnabledStatus":{"top.plfjy.bpsys.TeamJsonMaker":false}}""");
 Write(Path.Combine(p.D,"PluginConfigs","neo_bpsys_wpf.GameStopwatch","Settings.json"),"{}");
 Write(Path.Combine(p.D,"Plugins","never-load.dll"),"not real DLL");
 Write(Path.Combine(p.D,"TutorialState.json"),"""{"SchemaVersion":1,"CompletedFlows":{"fixture":{"Version":1,"CompletionKind":"Completed","CompletedAt":"2026-12-25T00:00:00+00:00"}},"CompletedPackages":{}}""");
 var team=new Team(Camp.Sur,TeamType.HomeTeam){Name="FixtureHome"};
 Write(Path.Combine(p.O,"team.json"),GameJson.WriteTeam(team));
 var game=new Game(team,new Team(Camp.Hun,TeamType.AwayTeam),GameProgress.Free);
 Write(Path.Combine(p.O,"GameInfoOutput","2026-12-25-00-00-00.json"),GameJson.WriteGame(game));
 if(package){
  var dir=Path.Combine(p.D,"FrontedLayoutPackages","fixture");
  Directory.CreateDirectory(Path.Combine(dir,"FrontedLayouts"));File.Copy(Path.Combine(templates,"BpWindow.json"),Path.Combine(dir,"FrontedLayouts","BpWindow.json"));
  Write(Path.Combine(dir,"manifest.json"),"""{"Format":"neo-bpsys-bpui","FormatVersion":3,"LayoutModel":"WindowCentric","LayoutSchemaVersion":3,"PackageId":"fixture","Name":"Fixture","Content":{"Layouts":[{"Window":"BpWindow","Path":"FrontedLayouts/BpWindow.json"}],"CustomWindows":[],"Resources":[]}}""");
  Write(Path.Combine(p.D,"FrontedLayoutPackages","active-package.json"),"""{"PackageId":"fixture"}""");
 }
}
var a=Paths("normal");Seed(a);var oldConfig=Path.Combine(a.D,"Config.json");var oldHash=Hash(oldConfig);
var service=Service(a);
using(var f=new FileStream(oldConfig,FileMode.Open,FileAccess.Read,FileShare.None)){
 var detection=service.Detect();Check(detection.HasLegacyData&&!detection.Completed&&detection.Categories.Count>=4&&!Directory.Exists(a.N),"existence-only detection under exclusive source lock");
 var declined=await service.MigrateAsync(false);Check(declined.Status==LegacyUserDataMigrationStatus.Declined&&!Directory.Exists(a.N)&&!Directory.Exists(a.P),"decline no destination mutation");
}
List<LegacyUserDataMigrationProgress> events=[];
var result=await service.MigrateAsync(true,new InlineProgress<LegacyUserDataMigrationProgress>(events.Add));
Check(result.Status==LegacyUserDataMigrationStatus.Completed&&result.SettingsApplied&&result.FilesCopied>5&&File.Exists(result.ReportPath),"consented migration completes with report");
Check(Hash(oldConfig)==oldHash&&File.Exists(Path.Combine(a.D,"Plugins","never-load.dll")),"source unchanged");
var settings=GameJson.ReadSettings(File.ReadAllText(Path.Combine(a.N,"Settings.json")));
Check(settings.IsClassicMode&&!settings.IsRecordGlobalBan&&settings.GameStateSaveDirectory==Path.Combine(a.P,"GameInfoOutput")&&!settings.IsGameStateSaveDirectoryPromptSuppressed,"actual Settings schema and safe redirected output");
using(var raw=JsonDocument.Parse(File.ReadAllText(Path.Combine(a.N,"Settings.json"))))Check(raw.RootElement.GetProperty("ExtensionTeamJsonMakerEnabled").ValueKind==JsonValueKind.False,"actual old builtin status mapped");
Check(GameJson.ReadTeam(File.ReadAllText(Path.Combine(a.P,"team.json"))).Name=="FixtureHome","actual team file remains readable");
Check(GameJson.ReadGame(File.ReadAllText(Path.Combine(a.P,"GameInfoOutput","2026-12-25-00-00-00.json"))).SurTeam.Name=="FixtureHome","actual archived match remains readable");
Check(File.Exists(Path.Combine(a.N,"PluginConfigs","neo_bpsys_wpf.GameStopwatch","Settings.json"))&&!Directory.Exists(Path.Combine(a.N,"Plugins")),"supported plugin config, no dynamic DLLs");
var ts=await new PortableTourStateStore(Path.Combine(a.N,"TutorialState.json")).LoadAsync();
Check(ts.CompletedFlows.ContainsKey("fixture")&&ts.SkippedFlows.Count==0,"real tour completion not fabricated");
var front=FrontedPackage.LoadDirectory(File.ReadAllText(Path.Combine(a.N,"ActiveFrontPackage.txt")));Check(front.PackageId=="fixture"&&front.Windows.Count==1,"actual frontend loaded active V3 package");
Check(events.Any(e=>e.Phase==LegacyUserDataMigrationPhase.Copying&&e.BytesCompleted>0)&&events.Any(e=>e.Phase==LegacyUserDataMigrationPhase.Committing)&&events[^1].Phase==LegacyUserDataMigrationPhase.Completed,"real phase/byte progress");
var again=await Service(a).MigrateAsync(true);Check(again.Status==LegacyUserDataMigrationStatus.AlreadyCompleted&&again.FilesCopied==result.FilesCopied,"restart idempotent");
var c=Paths("conflict");Seed(c,false);Write(Path.Combine(c.N,"Settings.json"),"new-file");Write(Path.Combine(c.P,"team.json"),"existing-team");
var conflict=await Service(c).MigrateAsync(true);
Check(conflict.Status==LegacyUserDataMigrationStatus.Completed&&!conflict.SettingsApplied&&conflict.Conflicts.Contains("Data/Settings.json")&&conflict.Conflicts.Contains("Output/team.json"),"conflicts reported without overwrite");
Check(File.ReadAllText(Path.Combine(c.N,"Settings.json"))=="new-file"&&File.ReadAllText(Path.Combine(c.P,"team.json"))=="existing-team"&&Directory.EnumerateFiles(Path.Combine(c.N,"LegacyUserMigration","Conflicts"),"team.json",SearchOption.AllDirectories).Any(),"conflict copies retained");
foreach(var phase in new[]{LegacyUserDataMigrationPhase.Copying,LegacyUserDataMigrationPhase.Committing}){
 var x=Paths("cancel-"+phase);Seed(x,false);using var token=new CancellationTokenSource();
 var cancelled=await Service(x).MigrateAsync(true,new InlineProgress<LegacyUserDataMigrationProgress>(v=>{if(v.Phase==phase)token.Cancel();}),token.Token);
 Check(cancelled.Status==LegacyUserDataMigrationStatus.Cancelled&&!File.Exists(Path.Combine(x.N,"Settings.json"))&&!File.Exists(Path.Combine(x.P,"team.json"))&&!File.Exists(Path.Combine(x.N,"LegacyUserMigration","completed.json")),"cancel rolls back "+phase);
 Check((await Service(x).MigrateAsync(true)).Status==LegacyUserDataMigrationStatus.Completed,"retry succeeds "+phase);
}
var recovery=Paths("recover");Seed(recovery,false);
string jId=Guid.NewGuid().ToString("N"),stale=Path.Combine(recovery.N,"Settings.json");Write(stale,"stale transaction");
Directory.CreateDirectory(Path.Combine(recovery.N,"LegacyUserMigration","stage-"+jId));
Write(Path.Combine(recovery.N,"LegacyUserMigration","journal.json"),"{\"Id\":\""+jId+"\",\"Entries\":[{\"Root\":\"Data\",\"Relative\":\"Settings.json\",\"Sha256\":\""+Hash(stale)+"\",\"Length\":17,\"Index\":0,\"Prepared\":true}]}");
Check((await Service(recovery).MigrateAsync(true)).SettingsApplied&&GameJson.ReadSettings(File.ReadAllText(stale)).IsClassicMode,"restart recovers journal and retries");
var v2=Paths("v2");Directory.CreateDirectory(v2.D);Directory.CreateDirectory(v2.O);
File.Copy(Path.Combine(AppContext.BaseDirectory,"fixtures","LegacyV2Config.fixture.json"),Path.Combine(v2.D,"Config.json"));
File.Copy(Path.Combine(AppContext.BaseDirectory,"fixtures","BpWindowConfig-BaseCanvas.fixture.json"),Path.Combine(v2.D,"BpWindowConfig-BaseCanvas.json"));
var migratedV2=await Service(v2).MigrateAsync(true);
Check(migratedV2.Status==LegacyUserDataMigrationStatus.Completed&&migratedV2.SettingsApplied,"legacy v2 actual settings converted");
var v2pkg=FrontedPackage.LoadDirectory(File.ReadAllText(Path.Combine(v2.N,"ActiveFrontPackage.txt")));
Check(v2pkg.Windows.Any(w=>w.Window=="BpWindow"),"original v2 layout conversion real FrontedPackage");
var local=Paths("local");Seed(local,false);
var userLayout=Path.Combine(local.D,"FrontedLayouts","BpWindow.json");
var layoutNode=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(templates,"BpWindow.json")))!.AsObject();
layoutNode["CanvasSettings"]!["BackgroundImage"]="bpui://local/resources/images/fixture.png";
Write(userLayout,layoutNode.ToJsonString());
var resource=Path.Combine(local.D,"FrontedLayoutPackages","local","resources","images","fixture.png");
Directory.CreateDirectory(Path.GetDirectoryName(resource)!);File.WriteAllBytes(resource,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aS/0AAAAASUVORK5CYII="));
var migratedLocal=await Service(local).MigrateAsync(true);
var localPackage=FrontedPackage.LoadDirectory(File.ReadAllText(Path.Combine(local.N,"ActiveFrontPackage.txt")));
var resolver=new FrontedResourceResolver(templates,localPackage.Root,localPackage.PackageId);
Check(migratedLocal.Status==LegacyUserDataMigrationStatus.Completed&&resolver.Resolve("bpui://"+localPackage.PackageId+"/resources/images/fixture.png") is {} resolved&&Hash(resolved)==Hash(resource),"local v3 resource URI rebased and actual resolver finds original bytes");
var unsafePaths=Paths("links");Seed(unsafePaths,false);
var outside=Path.Combine(baseRoot,"outside-synthetic");Directory.CreateDirectory(outside);Write(Path.Combine(outside,"sentinel.json"),"{}");
var link=Path.Combine(unsafePaths.D,"FrontedLayouts","outside-link");Directory.CreateDirectory(Path.GetDirectoryName(link)!);
bool linked=false;
try{Directory.CreateSymbolicLink(link,outside);linked=true;}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Console.WriteLine("SKIP symbolic link creation unavailable");}
if(linked){
 var skip=await Service(unsafePaths).MigrateAsync(true);
 Check(skip.Status==LegacyUserDataMigrationStatus.Completed&&!Directory.EnumerateFiles(unsafePaths.N,"sentinel.json",SearchOption.AllDirectories).Any()&&File.Exists(Path.Combine(outside,"sentinel.json")),"real reparse link skipped without access");
}
try{_=new LegacyUserDataMigrationService(a.D,a.O,a.D,a.P);throw new Exception("Not rejected");}catch(ArgumentException){Check(true,"overlapping source/dest rejected");}
var dep=Paths("plugin-dependency");Seed(dep,true);var depLayout=Path.Combine(dep.D,"FrontedLayoutPackages","fixture","FrontedLayouts","BpWindow.json");
var depNode=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(depLayout))!.AsObject();
depNode["ControlLayout"]!["RequiredPlugins"]=new System.Text.Json.Nodes.JsonArray(System.Text.Json.Nodes.JsonValue.Create("thirdparty.fixture"));
Write(depLayout,depNode.ToJsonString());
Check((await Service(dep).MigrateAsync(true)).Status==LegacyUserDataMigrationStatus.Completed&&!File.Exists(Path.Combine(dep.N,"ActiveFrontPackage.txt"))&&Directory.EnumerateFiles(Path.Combine(dep.N,"FrontedPackages"),"manifest.json",SearchOption.AllDirectories).Any(),"old plugin-dependent layout safely imported but not auto activated");
var marker=Path.Combine(a.N,"LegacyUserMigration","completed.json");
using(var completedDoc=JsonDocument.Parse(File.ReadAllText(marker))){
 var completedId=completedDoc.RootElement.GetProperty("Id").GetString()!;
 Write(Path.Combine(a.N,"LegacyUserMigration","journal.json"),"{\"Id\":\""+completedId+"\",\"Entries\":[{\"Root\":\"Data\",\"Relative\":\"Settings.json\",\"Sha256\":\""+Hash(Path.Combine(a.N,"Settings.json"))+"\",\"Length\":0,\"Index\":0,\"Prepared\":true}]}");
}
Check((await Service(a).MigrateAsync(true)).Status==LegacyUserDataMigrationStatus.AlreadyCompleted&&File.Exists(Path.Combine(a.N,"Settings.json")),"completed marker wins over leftover prepared journal after stage cleanup");
var media=Paths("declared-resource");Seed(media,true);
var mediaRoot=Path.Combine(media.D,"FrontedLayoutPackages","fixture");var mf=Path.Combine(mediaRoot,"manifest.json");
var manifestNode=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(mf))!.AsObject();
var declared=(System.Text.Json.Nodes.JsonArray)manifestNode["Content"]!["Resources"]!;
var sourceFiles=new[]{("Image","resources/images/nested/fixture.png",File.ReadAllBytes(resource)),("Font","resources/fonts/nested/NotoSans-Bold.ttf",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"fixtures","NotoSans-Bold.ttf"))),("Video","resources/videos/nested/fixture.mp4",new byte[]{0,0,0,20,102,116,121,112,105,115,111,109,0,0,0,0,105,115,111,109})};
foreach(var entry in sourceFiles){
 var real=Path.Combine(mediaRoot,entry.Item2);Directory.CreateDirectory(Path.GetDirectoryName(real)!);File.WriteAllBytes(real,entry.Item3);
 declared.Add((System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject{["Id"]=entry.Item1,["Kind"]=entry.Item1,["Path"]=entry.Item2,["Uri"]="bpui://fixture/"+entry.Item2,["Sha256"]=Hash(real)});
}
Write(mf,manifestNode.ToJsonString());
var migratedMedia=await Service(media).MigrateAsync(true);
var preserved=FrontedPackage.LoadDirectory(File.ReadAllText(Path.Combine(media.N,"ActiveFrontPackage.txt")));
var mres=preserved.CreateResourceResolver(templates);
Check(migratedMedia.Status==LegacyUserDataMigrationStatus.Completed&&Hash(Path.Combine(preserved.Root,"manifest.json"))==Hash(mf),"declared v3 manifest path and checksum preserved");
foreach(var entry in sourceFiles){
 var original=Path.Combine(mediaRoot,entry.Item2);var migrated=mres.Resolve("bpui://fixture/"+entry.Item2);
 Check(migrated!=null&&Hash(migrated)==Hash(original)&&Path.GetRelativePath(preserved.Root,migrated).Replace('\\','/')==entry.Item2,"declared "+entry.Item1+" nested path/hash preserved and real resolver opens");
}
Console.WriteLine($"LEGACY_USER_MIGRATION_RESULT {count}/{count}");
sealed class InlineProgress<T>(Action<T> act):IProgress<T>{public void Report(T value)=>act(value);}
