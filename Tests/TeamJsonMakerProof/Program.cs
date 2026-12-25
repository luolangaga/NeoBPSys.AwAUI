using System.Text.Json;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.TeamJsonMaker;
using CoreTeam=neo_bpsys_wpf.Core.Models.Team;
int count=0;
void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);count++;}
var document=new TeamJsonMakerDocument();
Check(document.SurMemberList.Count==4&&document.HunMemberList.Count==1&&document.ColorHex=="#FF337FB9","original default roster and color");
Check(!document.Remove(document.SurMemberList[0])&&!document.Remove(document.HunMemberList[0]),"minimum roster");
Check(document.Add(Camp.Sur)&&document.Add(Camp.Hun)&&document.SurMemberList.Count==5&&document.HunMemberList.Count==2,"add both camps");
Check(document.Remove(document.SurMemberList[4])&&document.Remove(document.HunMemberList[1]),"remove only extra slots");
Check(document.TrySetColor("#AABBCC")&&document.ColorHex=="#FFAABBCC","RGB normalize");
Check(document.TrySetColor("#7F112233")&&document.ColorHex=="#7F112233"&&!document.TrySetColor("garbage")&&document.ColorHex=="#7F112233","ARGB and invalid input keeps previous");
var oldJson="""
{
 "Name":"FixtureTeam","ColorHex":"#123456","ImageUri":"https://example.invalid/logo.png",
 "SurMemberList":[{"Name":"S-one","Camp":"Hun","ImageUri":"https://example.invalid/s1.png","IsActive":true}],
 "HunMemberList":[{"Name":"H-one","Camp":"Sur","ImageUri":null,"IsActive":true}]
}
""";
var imported=TeamJsonMakerFiles.Parse(oldJson);
Check(imported.Name=="FixtureTeam"&&imported.ColorHex=="#FF123456"&&imported.ImageUri=="https://example.invalid/logo.png","old team metadata roundtrip and URI preserved");
Check(imported.SurMemberList.Count==4&&imported.HunMemberList.Count==1&&imported.SurMemberList.All(m=>m.Camp==Camp.Sur)&&imported.HunMemberList.All(m=>m.Camp==Camp.Hun),"normalize wrong imported camp and pad slots");
Check(imported.SurMemberList[0].Name=="S-one"&&imported.SurMemberList[0].ImageUri=="https://example.invalid/s1.png"&&imported.HunMemberList[0].ImageUri is null,"original nullable image link and legacy IsActive ignored");
var exported=TeamJsonMakerFiles.Serialize(imported);
using(var parsed=JsonDocument.Parse(exported)){
var root=parsed.RootElement;var m=root.GetProperty("SurMemberList")[0];
Check(root.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(new[]{"Name","ColorHex","ImageUri","SurMemberList","HunMemberList"}),"exact team schema");
Check(m.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(new[]{"Name","Camp","ImageUri"})&&m.GetProperty("Camp").GetString()=="Sur","exact member schema string enum");
}
Check(exported.Contains("\n")&&GameJson.ReadTeam(exported).SurMemberList[0].Name=="S-one","original host GameJson contract");
var empty=TeamJsonMakerFiles.Parse("{}");
Check(empty.Name==""&&empty.ImageUri==""&&empty.ColorHex=="#FF337FB9"&&empty.SurMemberList.Count==4,"missing fields original fallback");
try{TeamJsonMakerFiles.Parse("null");throw new Exception("not rejected");}catch(JsonException){Check(true,"null input rejected");}
try{TeamJsonMakerFiles.Parse("{invalid");throw new Exception("not rejected");}catch(JsonException){Check(true,"malformed input rejected");}
string folder=Path.Combine(AppContext.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
string file=Path.Combine(folder,"team.json");
await TeamJsonMakerFiles.ExportFileAsync(file,exported,false);
Check(File.Exists(file)&&(await TeamJsonMakerFiles.ImportFileAsync(file)).Name=="FixtureTeam","actual file roundtrip");
var target=new CoreTeam(Camp.Hun,TeamType.AwayTeam);
var service=new PortableTeamMediaService(Path.Combine(folder,"media"));
var prepared=await service.PrepareImportAsync(file,target);
PortableTeamMediaService.ApplyImportedTeam(target,prepared);
Check(target.TeamType==TeamType.AwayTeam&&target.Name=="FixtureTeam"&&target.SurMemberList[0].Name=="S-one"&&target.ImageUri=="https://example.invalid/logo.png","real host Page Team import compatible, away identity intact");
imported.Name="Updated";var updated=TeamJsonMakerFiles.Serialize(imported);
try{await TeamJsonMakerFiles.ExportFileAsync(file,updated,false);throw new Exception("overwrote");}catch(IOException){Check((await TeamJsonMakerFiles.ImportFileAsync(file)).Name=="FixtureTeam","overwrite denied without confirmation");}
await TeamJsonMakerFiles.ExportFileAsync(file,updated,true);
Check((await TeamJsonMakerFiles.ImportFileAsync(file)).Name=="Updated"&&!Directory.GetFiles(folder,"*.tmp").Any(),"confirmed atomic overwrite");
using(var cts=new CancellationTokenSource()){cts.Cancel();try{await TeamJsonMakerFiles.ExportFileAsync(file,exported,true,cts.Token);throw new Exception("not cancelled");}catch(OperationCanceledException){Check((await TeamJsonMakerFiles.ImportFileAsync(file)).Name=="Updated","cancel preserves target");}}
Check(!Directory.GetFiles(folder,"*.tmp").Any(),"cancel cleans only own temporary file");
Console.WriteLine($"TEAM_JSON_MAKER_RESULT {count}/{count}");
