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
        return Btn(count>0?$"🔔 公告 ({count})":"🔔 公告",OpenAnnouncements);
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
            Tx(announcementStatus.Value,"subtitle"),
            Row(Btn(announcementBusy.Value?"同步中…":"刷新",()=>_=RefreshAnnouncementsPage()),Btn("稍后阅读",CloseModal),Btn("全部标为已读",()=>_=MarkAnnouncementsSeen(),"btn btn-primary"))
        };
        foreach(var announcement in service.Announcements)
        {
            bool expanded=announcementExpanded.GetValueOrDefault(announcement.Id);
            bool isNew=!unseen.Contains(announcement.Id);
            string level=announcement.Level switch{RemoteAnnouncementLevel.Critical=>"重要",RemoteAnnouncementLevel.Warning=>"警告",_=>"信息"};
            var children=new List<Node>{Row(Tx(level,"subtitle"),Tx(announcement.PublishedAt.ToLocalTime().ToString("yyyy/MM/dd",CultureInfo.InvariantCulture),"subtitle"),Box("grow"),isNew?Tx("未读","subtitle"):Tx("已读","subtitle")),
                Btn((expanded?"⌄ ":"› ")+AnnouncementText(announcement.Title),()=>{announcementExpanded[announcement.Id]=!expanded;announcementRevision.Value++;Refresh();})};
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
    Uri? migrationUpdateNotes;
    string MigrationFeedConfig=>Path.Combine(AppConstants.AppDataPath,"UpdateFeed.json");
    void OpenMigrationUpdateCheck()
    {
        migrationUpdateStatus.Value="正在检查…";migrationUpdateNotes=null;
        ShowModal(()=>Box("column",Tx("检查迁移版更新","heading"),Tx(migrationUpdateStatus.Value),
            Tx("仅检查 NeoBPSys.AwAUI 独立发行源的版本信息，不会下载或安装原 WPF 发行包。","subtitle"),
            Tx("本地发布源配置："+MigrationFeedConfig,"subtitle"),
            migrationUpdateNotes is {} link?Btn("查看发行说明",()=>Confirm("打开发行说明",link.AbsoluteUri,()=>_=Platform.Launcher.LaunchUriAsync(link))):Box("row"),
            Row(Btn(migrationUpdateBusy.Value?"检查中…":"重新检查",()=>_=CheckMigrationUpdates()),Btn("关闭",CloseModal))));
        _=CheckMigrationUpdates();
    }
    async Task CheckMigrationUpdates()
    {
        if(migrationUpdateBusy.Value)return;
        migrationUpdateBusy.Value=true;migrationUpdateNotes=null;
        try{
            var checker=new MigrationUpdateService(()=>new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(6)}){Timeout=TimeSpan.FromSeconds(12)},MigrationFeedConfig);
            var result=await checker.CheckAsync();migrationUpdateNotes=result.Notes;
            migrationUpdateStatus.Value=result.Status switch{
                "unpublished"=>"当前为 3.2.7 上游基线的本地 AwAUI 迁移版本；尚未配置本迁移版正式发布源。",
                "available"=>$"发现迁移版新版本：{result.Latest}（本机发布版本 {result.Current}）。",
                "current"=>$"本机迁移版 {result.Current} 已是配置发布源的最新版本。",
                "invalid"=>"发布源配置或产品标识无效，已停止检查。",
                _=>"暂时无法连接迁移版发布源。"};
        }finally{migrationUpdateBusy.Value=false;Refresh();}
    }
}