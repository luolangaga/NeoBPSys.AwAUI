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
    updateManifest="""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","version":"2.0.0","releaseNotesMarkdown":"# Release\n- Actual change\n<script>not executed</script>"}""";
      var withNotes=await updates.CheckAsync();
      Check(withNotes.Status=="available"&&withNotes.ReleaseNotesMarkdown?.Contains("Actual change")==true,"release note Markdown from correct product manifest preserved as literal text");
      updateManifest="""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","version":"2.0.0","releaseNotesMarkdown":123}""";
      Check((await updates.CheckAsync()).ReleaseNotesMarkdown is null,"malformed release notes ignored without blocking version metadata");
      updateManifest="{\"schemaVersion\":1,\"product\":\"NeoBPSys.AwAUI\",\"version\":\"2.0.0\",\"releaseNotesMarkdown\":\""+new string('x',32769)+"\"}";
      Check((await updates.CheckAsync()).ReleaseNotesMarkdown is null,"oversized release notes ignored while preserving bounded manifest");
      updateManifest="""{"schemaVersion":1,"product":"neo-bpsys-wpf","version":"99.0.0"}""";
    Check((await updates.CheckAsync()).Status=="invalid","original WPF release product rejected");
    updateManifest="""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","version":"1.0.0","releaseNotesUrl":"https://elsewhere.invalid/exec.exe"}""";
    var current=await updates.CheckAsync();
    Check(current.Status=="current"&&current.Notes is null,"foreign release URL ignored; current version correctly identified");
    byte[] packageBytes=new byte[200000];for(int i=0;i<packageBytes.Length;i++)packageBytes[i]=(byte)(i*13);
    var pin=Convert.ToHexString(SHA256.HashData(packageBytes));
    string configWithPin=$$"""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","currentVersion":"1.0.0","manifestUrl":"https://fixture.invalid/manifest.json","packageVersion":"2.0.0","packageSha256":"{{pin}}"}""";
    string manifestWithPackage=$$$"""{"schemaVersion":1,"product":"NeoBPSys.AwAUI","version":"2.0.0","package":{"url":"https://fixture.invalid/packages/../../file.zip","sha256":"{{{pin}}}","size":{{{packageBytes.Length}}}}}""";
    updateManifest=manifestWithPackage;
    Check((await updates.CheckAsync()).Package is null,"remote hash alone cannot authorize downloading");
    await File.WriteAllTextAsync(updateConfig,configWithPin);
    var package=(await updates.CheckAsync()).Package!;
    Check(package is not null&&package.Sha256==pin&&package.Bytes==packageBytes.Length,"independent local version and SHA256 pin match exact own product manifest");
    updateManifest=manifestWithPackage.Replace("fixture.invalid/packages","other.invalid/packages");
    Check((await updates.CheckAsync()).Package is null,"cross-origin package offer rejected");
    updateManifest=manifestWithPackage.Replace("2.0.0","3.0.0");
    Check((await updates.CheckAsync()).Package is null,"different release version cannot use previously pinned digest");
    updateManifest=manifestWithPackage.Replace(pin,new string('a',64));
    Check((await updates.CheckAsync()).Package is null,"manifest digest mismatch rejected before package request");
    updateManifest=manifestWithPackage.Replace(packageBytes.Length.ToString(),(MigrationUpdateStaging.MaxPackageBytes+1).ToString());
    Check((await updates.CheckAsync()).Package is null,"package size bound rejects oversized offer");
    var stageDir=Path.Combine(root,"stage");

    string partial=Path.Combine(stageDir,pin+".partial");string final=Path.Combine(stageDir,pin+".verified-package");
    string mode="normal";int requests=0;long? requestedFrom=null;
    var stage=new MigrationUpdateStaging(()=>new HttpClient(new FixtureHandler(PackageReply)),stageDir);
    HttpResponseMessage PackageReply(HttpRequestMessage request)
    {
        requests++;requestedFrom=request.Headers.Range?.Ranges.Single().From;
        if(mode=="redirect")return new(HttpStatusCode.OK){RequestMessage=new HttpRequestMessage(HttpMethod.Get,"https://other.invalid/file.zip"),Content=new ByteArrayContent(packageBytes)};
        if(mode=="3xx")return new(HttpStatusCode.Redirect){RequestMessage=request,Headers={Location=new Uri("https://other.invalid/file.zip")}};
        byte[] bytes=mode=="badHash"?new byte[packageBytes.Length]:packageBytes;
        if(mode=="short")bytes=bytes.Take(80000).ToArray();
        if(mode=="resume"||mode=="badRange")
        {
            long start=requestedFrom??0;
            var message=new HttpResponseMessage(HttpStatusCode.PartialContent){RequestMessage=request,Content=new ByteArrayContent(bytes[(int)start..])};
            message.Content.Headers.ContentRange=new System.Net.Http.Headers.ContentRangeHeaderValue(start+(mode=="badRange"?1:0),bytes.Length-1,bytes.Length);
            return message;
        }
        return new(HttpStatusCode.OK){RequestMessage=request,Content=new ByteArrayContent(bytes)};
    }
    mode="redirect";
    Check((await stage.DownloadAsync(package)).Status=="rejected"&&!File.Exists(final),"response redirect cannot become staged verified package");
    mode="3xx";
    Check((await stage.DownloadAsync(package)).Status=="unavailable"&&!File.Exists(final),"raw HTTP redirect is never followed");
    mode="short";
    Check((await stage.DownloadAsync(package)).Status=="rejected"&&!File.Exists(final),"inconsistent declared length rejected before saving");
    Directory.CreateDirectory(stageDir);
    await File.WriteAllBytesAsync(partial,packageBytes[..80000]);
    mode="badRange";
    Check((await stage.DownloadAsync(package)).Status=="rejected"&&new FileInfo(partial).Length==80000,"incorrect Content-Range retains previous partial only");
    mode="resume";
    var done=await stage.DownloadAsync(package);
    Check(done.Status=="verified"&&done.Path==final&&requestedFrom==80000&&!File.Exists(partial)&&SHA256.HashData(await File.ReadAllBytesAsync(final)).SequenceEqual(Convert.FromHexString(pin)),"safe Range resume verified complete bytes and confined filename");
    int cachedRequests=requests;
    Check((await stage.DownloadAsync(package)).Status=="verified"&&requests==cachedRequests,"already staged file reverified locally, no network");
    await File.WriteAllBytesAsync(final,[1,2,3]);
    mode="badHash";
    Check((await stage.DownloadAsync(package)).Status=="checksum-failed"&&!File.Exists(partial)&&!File.Exists(final),"tampered existing stage and corrupted new content removed");
    await File.WriteAllBytesAsync(partial,packageBytes[..80000]);
    mode="normal";
    Check((await stage.DownloadAsync(package)).Status=="verified"&&requestedFrom==80000,"HTTP 200 ignoring Range restarts full download safely");
    File.Delete(final);
    await File.WriteAllBytesAsync(partial,packageBytes[..10000]);
    await stage.CancelAsync(package);
    Check(!File.Exists(partial),"cancel clears incomplete bytes only");
    var pausedStage=new MigrationUpdateStaging(()=>new HttpClient(new FixtureHandler(request=>new HttpResponseMessage(HttpStatusCode.OK){RequestMessage=request,Content=new StreamContent(new PauseFixtureStream(packageBytes))})),stageDir);
    using var stop=new CancellationTokenSource();
    var progress=new InlineProgress(value=>{if(value>0)stop.Cancel();});
    var paused=await pausedStage.DownloadAsync(package,progress,stop.Token);
    Check(paused.Status=="paused"&&File.Exists(partial)&&!File.Exists(final),"cancel token pauses transfer and preserves partial");
    await pausedStage.CancelAsync(package);
    Check(!File.Exists(partial),"explicit cancel removes paused partial");
    Console.WriteLine($"PASS {checks}/{checks} NativeAOT announcement and migration update assertions; synthetic HttpMessageHandler only");
}finally{if(root.StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(root).StartsWith("NeoBP-announcement-fixture-")&&Directory.Exists(root))Directory.Delete(root,true);}
sealed class FixtureHandler(Func<HttpRequestMessage,HttpResponseMessage> response):HttpMessageHandler
{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>Task.FromResult(response(request));
}

sealed class InlineProgress(Action<long> callback):IProgress<long>{public void Report(long value)=>callback(value);}
sealed class PauseFixtureStream(byte[] original):MemoryStream(original)
{
    int calls;
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
    {
        if(++calls>1)await Task.Delay(250,token);
        return await base.ReadAsync(buffer,token);
    }
}

