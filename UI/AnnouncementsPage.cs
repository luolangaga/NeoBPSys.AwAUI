using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Models.RemoteAnnouncements;
using neo_bpsys_wpf.Services;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    RemoteAnnouncementService? announcementService;
    bool announcementCacheInitialized;
    readonly State<bool> announcementBusy=new(false);
    readonly State<int> announcementRevision=new(0);
    readonly State<string> announcementStatus=new("读取本地公告缓存");
    readonly Dictionary<string,bool> announcementExpanded=new(StringComparer.Ordinal);
    RemoteAnnouncementService AnnouncementsService=>announcementService??=new(
        ()=>new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(6)}){Timeout=TimeSpan.FromSeconds(12)},
        AppConstants.RemoteAnnouncementsPath,()=>CultureInfo.GetCultureInfo(locale.Value),"3.2.7");
    async Task InitializeAnnouncementCache()
    {
        if(announcementCacheInitialized)return;

        announcementCacheInitialized=true;
        try{await AnnouncementsService.InitializeFromCacheAsync();announcementStatus.Value="本地缓存 · 尚未联网刷新";}
        catch(Exception){announcementStatus.Value="本地缓存读取失败";}
        announcementRevision.Value++;Refresh();
    }
    Node AnnouncementBadge()
    {
        _=announcementRevision.Value;
        int count=AnnouncementsService.UnseenCount;
        var bell=new AwA.FluentUI.PathIcon("M12 2a5 5 0 0 0-5 5v3c0 2.2-1 4.3-2.6 5.8A1.2 1.2 0 0 0 5.2 18h13.6a1.2 1.2 0 0 0 .8-2.2A8 8 0 0 1 17 10V7a5 5 0 0 0-5-5Zm0 1.5A3.5 3.5 0 0 1 15.5 7v3c0 2.6 1 4.8 2.6 6.5H5.9A9.8 9.8 0 0 0 8.5 10V7A3.5 3.5 0 0 1 12 3.5ZM9.8 19.5a2.4 2.4 0 0 0 4.4 0l-1.4-.5a.9 .9 0 0 1-1.6 0Z"){Size=16};
        var button=new AwA.FluentUI.Button{Children=[bell,Tx("公告")],OnClick=_=>OpenAnnouncements(),Style="width:74px;height:31px;gap:6px;"};
        var wrapper=Styled("row","position:relative;",button);
        if(count>0)wrapper.Children.Add(Styled("home-announcement-count","position:absolute;right:-9px;top:-9px;min-width:20px;height:20px;pointer-events:none;",RawText(count>99?"99+":count.ToString(CultureInfo.InvariantCulture))));
        return wrapper;
    }
    void OpenAnnouncements()
    {
        announcementExpanded.Clear();
        var seen=AnnouncementsService.SeenAnnouncementIds;
        foreach(var item in AnnouncementsService.Announcements)announcementExpanded[item.Id]=!seen.Contains(item.Id)||ReferenceEquals(item,AnnouncementsService.Announcements.FirstOrDefault());
        ShowModal(AnnouncementCenter);
        _=RefreshAnnouncementsPage();
    }
    async Task RefreshAnnouncementsPage()
    {
        if(announcementBusy.Value)return;
        announcementBusy.Value=true;announcementStatus.Value="正在同步官方公告…";
        try{
            await InitializeAnnouncementCache();
            await AnnouncementsService.RefreshOnDemandAsync();
            var items=AnnouncementsService.Announcements;
            var seen=AnnouncementsService.SeenAnnouncementIds;
            foreach(var a in items)if(!announcementExpanded.ContainsKey(a.Id))announcementExpanded[a.Id]=!seen.Contains(a.Id)||ReferenceEquals(a,items.FirstOrDefault());
            announcementStatus.Value=AnnouncementsService.LastRefreshSucceeded?"已同步官方公告":"暂时无法连接公告服务器 · 显示最近有效缓存";
        }catch(Exception){announcementStatus.Value="公告刷新失败 · 显示最近有效缓存";}
        finally{announcementBusy.Value=false;announcementRevision.Value++;Refresh();}
    }
    async Task MarkAnnouncementsSeen()
    {
        try{await AnnouncementsService.MarkAllCurrentAsSeenAsync();announcementRevision.Value++;CloseModal();Refresh();}
        catch(Exception){announcementStatus.Value="无法保存已读状态，请重试";announcementRevision.Value++;Refresh();}
    }
    string AnnouncementText(Dictionary<string,string> values)
    {
        foreach(var key in new[]{locale.Value,"zh-CN","en-US"})if(values.TryGetValue(key,out var text)&&!string.IsNullOrWhiteSpace(text))return text;
        return values.Values.FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v))??"";
    }
    Node AnnouncementCenter()
    {
        _=announcementRevision.Value;
        var service=AnnouncementsService;
        var unseen=service.SeenAnnouncementIds.ToHashSet(StringComparer.Ordinal);
        var content=new List<Node>{
            Row(Tx("公告中心","heading"),Box("grow"),Tx($"未读 {service.UnseenCount}","subtitle")),
            TourTarget(Tx(announcementStatus.Value,"subtitle"),"ModuleAnnouncementStatus"),
            Row(Btn(announcementBusy.Value?"同步中…":"刷新",()=>_=RefreshAnnouncementsPage()),Btn("稍后阅读",CloseModal),Btn("全部标为已读",()=>_=MarkAnnouncementsSeen(),"btn btn-primary"))
        };
        foreach(var announcement in service.Announcements)
        {
            bool expanded=announcementExpanded.GetValueOrDefault(announcement.Id);
            bool isNew=!unseen.Contains(announcement.Id);
            string level=announcement.Level switch{RemoteAnnouncementLevel.Critical=>"重要",RemoteAnnouncementLevel.Warning=>"警告",_=>"信息"};
            var children=new List<Node>{Row(Tx(level,"subtitle"),Tx(announcement.PublishedAt.ToLocalTime().ToString("yyyy/MM/dd",CultureInfo.InvariantCulture),"subtitle"),Box("grow"),isNew?Tx("未读","subtitle"):Tx("已读","subtitle")),
                Btn((expanded?"⌄ ":"› ")+AnnouncementText(announcement.Title),()=>{announcementExpanded[announcement.Id]=!announcementExpanded.GetValueOrDefault(announcement.Id);announcementRevision.Value++;Refresh();})};
            if(expanded)
            {
                var body=AnnouncementText(announcement.Content);
                // Display the original Markdown as safe literal text, never execute HTML or code.
                // HTTP(S) links are surfaced separately and only opened after explicit confirmation.
                children.Add(new Text(body){Style="white-space:pre-wrap;word-break:break-word;line-height:1.5;max-width:100%;"});
                foreach(var link in FindAnnouncementLinks(body).Take(20))
                    children.Add(Btn("查看链接："+link.Host,()=>Confirm("打开外部链接",link.AbsoluteUri,()=>_=Platform.Launcher.LaunchUriAsync(link))));
            }
            content.Add(Box("card",children.ToArray()));
        }
        if(service.Announcements.Count==0)content.Add(Tx(announcementBusy.Value?"正在检查…":"暂无可显示的公告。"));
        return Box("column",content.ToArray());
    }
    static IEnumerable<Uri> FindAnnouncementLinks(string text)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(Match match in Regex.Matches(text,@"https?://[^\s<>""')\]]+",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100)))
        {
            string raw=match.Value.TrimEnd('.',',',';',':','!','?');
            if(Uri.TryCreate(raw,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&string.IsNullOrEmpty(uri.UserInfo)&&seen.Add(uri.AbsoluteUri))yield return uri;
        }
    }
    readonly State<string> migrationUpdateStatus=new("");
    readonly State<bool> migrationUpdateBusy=new(false);
    readonly State<long> migrationUpdateBytes=new(0);
    readonly State<int> migrationUpdateRevision=new(0);
    Uri? migrationUpdateNotes;
    readonly State<string?> migrationReleaseNotes=new((string?)null);
    readonly State<string?> migrationReleaseVersion=new((string?)null);
    MigrationUpdatePackage? migrationUpdatePackage;
    MigrationUpdateStaging? migrationStaging;
    CancellationTokenSource? migrationDownloadCancellation;
    bool migrationCancelRequested;
    string? migrationVerifiedPath;
    string MigrationFeedConfig=>Path.Combine(AppConstants.AppDataPath,"UpdateFeed.json");
    MigrationUpdateStaging Staging=>migrationStaging??=new(
        ()=>new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(6)}){Timeout=Timeout.InfiniteTimeSpan},
        Path.Combine(AppConstants.AppDataPath,"VerifiedUpdates"));
    void OpenMigrationUpdateCheck()
    {
        ShowModal(MigrationUpdatePanel);
        if(!migrationUpdateBusy.Value&&migrationDownloadCancellation is null&&migrationUpdatePackage is null)
            _=CheckMigrationUpdates();
    }
    Node MigrationUpdatePanel()
    {
        _=migrationUpdateRevision.Value;
        _=migrationUpdateBytes.Value;
        var offer=migrationUpdatePackage;
        var children=new List<Node>{
            Tx("检查迁移版更新","heading"),TourTarget(Tx(migrationUpdateStatus.Value),"ModuleUpdaterStatus"),
            Tx("仅下载当前 AwAUI 产品、与配置中的 SHA-256 固定值一致的软件包。不会安装原 WPF 发行包，也不会自动执行下载文件。","subtitle"),
            Tx("本地发行源配置："+MigrationFeedConfig,"subtitle")};
        if(migrationUpdateNotes is {} link)
            children.Add(Btn("查看发行说明",()=>_=Platform.Launcher.LaunchUriAsync(link)));
        if(offer is not null)
        {
            double percent=Math.Clamp(100.0*migrationUpdateBytes.Value/offer.Bytes,0,100);
            children.Add(Tx($"版本 {offer.Version}   {migrationUpdateBytes.Value/1048576.0:F2} / {offer.Bytes/1048576.0:F2} MiB   {percent:F1}%","subtitle"));
            if(migrationVerifiedPath is {} path)
            {
                children.Add(Tx("SHA-256 校验通过。已暂存到本地；尚未安装。","subtitle"));
                children.Add(new Text(path){Style="white-space:pre-wrap;word-break:break-word;max-width:100%;"});
                children.Add(Tx("正式发布需要平台安装包/签名及独立的用户确认机制，当前不执行安装。","subtitle"));
            }
            else if(migrationDownloadCancellation is not null)
                children.Add(Row(TourTarget(Btn("暂停",()=>migrationDownloadCancellation?.Cancel()),"ModuleUpdatePause"),TourTarget(Btn("取消下载",()=>{migrationCancelRequested=true;migrationDownloadCancellation?.Cancel();}),"ModuleUpdateCancel")));
            else children.Add(Row(TourTarget(Btn("下载 / 继续下载",()=>_=DownloadMigrationUpdate()),"ModuleUpdateDownload"),Btn("清除未完成下载",()=>_=CancelMigrationPartial())));
        }
        children.Add(Row(Btn(migrationUpdateBusy.Value?"检查中…":"重新检查",()=>_=CheckMigrationUpdates()),Btn("关闭",CloseModal)));
        return Box("column",children.ToArray());
    }
    async Task CheckMigrationUpdates()
    {
        if(migrationUpdateBusy.Value||migrationDownloadCancellation is not null)return;
        migrationUpdateBusy.Value=true;migrationUpdateNotes=null;migrationReleaseNotes.Value=null;migrationReleaseVersion.Value=null;migrationUpdatePackage=null;migrationVerifiedPath=null;migrationUpdateBytes.Value=0;
        migrationUpdateStatus.Value="正在检查…";migrationUpdateRevision.Value++;
        try{
            var checker=new MigrationUpdateService(()=>new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(6)}){Timeout=TimeSpan.FromSeconds(12)},MigrationFeedConfig);
            var result=await checker.CheckAsync();migrationUpdateNotes=result.Notes;migrationUpdatePackage=result.Package;migrationReleaseNotes.Value=result.ReleaseNotesMarkdown;migrationReleaseVersion.Value=result.Latest;
            migrationUpdateStatus.Value=result.Status switch{
                "unpublished"=>"当前为 3.2.7 功能基线的 AwAUI 迁移版本。尚未配置正式发行源。",
                "available" when result.Package is not null=>$"发现已固定 SHA-256 的新版：{result.Latest}（当前 {result.Current}）。",
                "available"=>$"发现版本信息 {result.Latest}（当前 {result.Current}），未配置可验证的软件包，不能下载。",
                "current"=>$"当前迁移版 {result.Current} 已是配置发行源中的最新版本。",
                "invalid"=>"发行源配置或产品标识无效，已停止检查。",
                _=>"暂时无法连接迁移版发行源。"};
        }finally{migrationUpdateBusy.Value=false;migrationUpdateRevision.Value++;Refresh();}
    }
    async Task DownloadMigrationUpdate()
    {
        if(migrationDownloadCancellation is not null||migrationUpdateBusy.Value||migrationUpdatePackage is not {} package)return;
        using var token=new CancellationTokenSource();
        migrationDownloadCancellation=token;migrationCancelRequested=false;migrationUpdateStatus.Value="下载并校验中…";migrationUpdateRevision.Value++;Refresh();
        try
        {
            var result=await Staging.DownloadAsync(package,new Progress<long>(bytes=>{if(ReferenceEquals(migrationDownloadCancellation,token)&&!migrationCancelRequested)migrationUpdateBytes.Value=bytes;}),token.Token);
            migrationUpdateBytes.Value=result.Bytes;
            if(migrationCancelRequested)
            {
                await Staging.CancelAsync(package);migrationUpdateBytes.Value=0;
                migrationUpdateStatus.Value=result.Status=="verified"?"下载完成后才收到取消请求；已校验文件仍保留。":"已取消并清除未完成下载。";
            }
            else migrationUpdateStatus.Value=result.Status switch{
                "verified"=>"软件包已下载并通过 SHA-256 校验，尚未安装。",
                "paused"=>"已暂停，可安全继续下载。",
                "checksum-failed"=>"软件包 SHA-256 不匹配，已丢弃。",
                "rejected"=>"服务器响应不符合固定包约束，未接受。",
                "incomplete"=>"下载未完成，可继续下载。",
                _=>"下载暂时无法完成，可重试。"};
            migrationVerifiedPath=result.Status=="verified"?result.Path:null;
        }
        catch(Exception){migrationUpdateStatus.Value="无法完成暂存操作，请检查本地空间或权限。";}
        finally{migrationDownloadCancellation=null;migrationUpdateRevision.Value++;Refresh();}
    }
    async Task CancelMigrationPartial()
    {
        if(migrationDownloadCancellation is not null||migrationUpdateBusy.Value||migrationUpdatePackage is not {} package)return;
        migrationUpdateBusy.Value=true;
        try{await Staging.CancelAsync(package);migrationUpdateBytes.Value=0;migrationUpdateStatus.Value="已清除未完成下载。";}
        catch(Exception){migrationUpdateStatus.Value="无法清除未完成下载。";}
        finally{migrationUpdateBusy.Value=false;migrationUpdateRevision.Value++;Refresh();}
    }
}




