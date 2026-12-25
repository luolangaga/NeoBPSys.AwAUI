using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Models.RemoteAnnouncements;
using neo_bpsys_wpf.Services;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

string root=Path.Combine(Path.GetTempPath(),"NeoBP-announcement-fixture-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int checks=0;
void Check(bool result,string name){if(!result)throw new Exception("FAIL "+name);checks++;Console.WriteLine("PASS "+name);}
var official=new RemoteAnnouncement{SchemaVersion=1,Id="fixture",PublishedAt=DateTimeOffset.UtcNow,Level=RemoteAnnouncementLevel.Warning,
  Title=new(){["zh-CN"]="Fixture title"},Content=new(){["zh-CN"]="Literal <script>never execute</script> https://example.invalid"},Channels=["release"]};
byte[] body=JsonSerializer.SerializeToUtf8Bytes(official,AnnouncementJson.Default.RemoteAnnouncement);
var entry=new RemoteAnnouncementManifestEntry{Id=official.Id,Enabled=true,Channels=["release"],Sha256=Convert.ToHexString(SHA256.HashData(body)),Path="announcements/fixture.json",MinAppVersion="3.2.0",MaxAppVersion="3.2.7"};
var manifest=new RemoteAnnouncementManifest{SchemaVersion=1,Announcements=[entry]};
var calls=new List<Uri>();
bool offline=false,badHash=false,blockGitee=true;
HttpClient Client()=>new(new FixtureHandler(request=>{
    Uri uri=request.RequestUri!;calls.Add(uri);
    if(offline||blockGitee&&uri.Host=="gitee.com")return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
    byte[] payload=uri.AbsolutePath.EndsWith("manifest.json")?JsonSerializer.SerializeToUtf8Bytes(manifest,AnnouncementJson.Default.RemoteAnnouncementManifest):badHash?[0,1,2]:body;
    return new(HttpStatusCode.OK){Content=new ByteArrayContent(payload),RequestMessage=request};
}));
try{
    var service=new RemoteAnnouncementService(Client,root,()=>CultureInfo.GetCultureInfo("zh-CN"));
    await service.InitializeFromCacheAsync();Check(calls.Count==0&&service.UnseenCount==0,"offline initialization makes no network requests");
    await service.RefreshOnDemandAsync();
    Check(service.LastRefreshSucceeded&&service.UnseenCount==1,"valid SHA-256 and applicable original manifest accepted after fallback");
    Check(calls.First().Host=="gitee.com"&&calls.Any(u=>u.Host=="raw.githubusercontent.com"),"official simplified Chinese Gitee then GitHub fallback");
    Check(service.Announcements.Single().Content["zh-CN"].Contains("<script>"),"untrusted body preserved as text, not interpreted in service");
    await service.MarkAllCurrentAsSeenAsync();Check(service.UnseenCount==0,"mark all read");
    var reopened=new RemoteAnnouncementService(Client,root,()=>CultureInfo.GetCultureInfo("zh-CN"));
    await reopened.InitializeFromCacheAsync();
    Check(reopened.Announcements.Count==1&&reopened.UnseenCount==0,"restart loads verified cache and persistent read state");
    var changed=official;changed.Content["zh-CN"]="new body";
    body=JsonSerializer.SerializeToUtf8Bytes(changed,AnnouncementJson.Default.RemoteAnnouncement);
    entry.Sha256=Convert.ToHexString(SHA256.HashData(body));badHash=true;blockGitee=false;
    await reopened.RefreshOnDemandAsync();
    Check(!reopened.LastRefreshSucceeded&&reopened.Announcements.Single().Content["zh-CN"].Contains("<script>"),"hash mismatch retains last good state");
    badHash=false;
    await reopened.RefreshOnDemandAsync();
    Check(reopened.LastRefreshSucceeded&&reopened.Announcements.Single().Content["zh-CN"]=="new body","modified valid body atomically replaces old manifest");
    offline=true;await reopened.RefreshOnDemandAsync();
    Check(!reopened.LastRefreshSucceeded&&reopened.Announcements.Count==1,"all sources offline retains cache");
    offline=false;entry.Path="../escape.json";entry.Sha256=new string('a',64);
    calls.Clear();await reopened.RefreshOnDemandAsync();
    Check(!reopened.LastRefreshSucceeded&&calls.All(x=>x.AbsolutePath.EndsWith("manifest.json"))&&reopened.Announcements.Count==1,"path traversal rejected without body request");
    entry.Path="announcements/fixture.json";entry.MinAppVersion="9.0.0";entry.Sha256=Convert.ToHexString(SHA256.HashData(body));
    await reopened.RefreshOnDemandAsync();
    Check(reopened.LastRefreshSucceeded&&reopened.Announcements.Count==0,"version-filtered original manifest hides future-only announcements");
    string updateConfig=Path.Combine(root,"UpdateFeed.json");
    int updateCalls=0;
    string updateManifest="""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","version":"2.0.0","releaseNotesUrl":"https://fixture.invalid/release"}""";
    var updates=new MigrationUpdateService(()=>new HttpClient(new FixtureHandler(request=>{updateCalls++;return new HttpResponseMessage(HttpStatusCode.OK){RequestMessage=request,Content=new StringContent(updateManifest)};})),updateConfig);
    Check((await updates.CheckAsync()).Status=="unpublished"&&updateCalls==0,"no migration release feed does not contact network");
    await File.WriteAllTextAsync(updateConfig,"""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","currentVersion":"1.0.0","manifestUrl":"https://fixture.invalid/manifest.json"}""");
    var available=await updates.CheckAsync();
    Check(available.Status=="available"&&available.Latest=="2.0.0"&&available.Notes?.Host=="fixture.invalid","configured own product metadata-only update");
    updateManifest="""{"schemaVersion":1,"product":"neo-bpsys-wpf","version":"99.0.0"}""";
    Check((await updates.CheckAsync()).Status=="invalid","original WPF release product rejected");
    updateManifest="""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","version":"1.0.0","releaseNotesUrl":"https://elsewhere.invalid/exec.exe"}""";
    var current=await updates.CheckAsync();
    Check(current.Status=="current"&&current.Notes is null,"foreign release URL ignored; current version correctly identified");
    Console.WriteLine($"PASS {checks}/{checks} NativeAOT announcement and migration update assertions; synthetic HttpMessageHandler only");
}finally{if(root.StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(root).StartsWith("NeoBP-announcement-fixture-")&&Directory.Exists(root))Directory.Delete(root,true);}
sealed class FixtureHandler(Func<HttpRequestMessage,HttpResponseMessage> response):HttpMessageHandler
{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>Task.FromResult(response(request));
}
