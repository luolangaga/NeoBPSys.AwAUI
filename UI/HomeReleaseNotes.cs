// Original HomePage layout / HomePageViewModel release-note behavior, adapted for the new product identity.
using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly State<bool> homeNotesExpanded=new(false);
    bool homeNotesInitialized;
    Node HomeLink(string title,string uri)=>new F.HyperlinkButton{
       Children=[new F.SymbolIcon(F.Symbol.Link){Size=19},Tx(title)],NavigateUri=uri,
       OnNavigate=destination=>_=Platform.Launcher.LaunchUriAsync(destination),
       Style="color:#d3d3d3;font-size:12px;gap:5px;height:32px;padding:0 12px;"
    };
    Node HomeReleaseNotesExpander()
    {
        _=migrationUpdateRevision.Value;
        if(!homeNotesInitialized){homeNotesInitialized=true;homeNotesExpanded.Value=!NeoApplication.CaptureTest&&settings.ShowAfterUpdateTip&&File.Exists(MigrationFeedConfig);}
        var header=Row(new F.SymbolIcon(F.Symbol.Document){Size=20},Tx("更新公告"));
        return new F.Expander{
            Header=header,IsExpanded=homeNotesExpanded.Value,AriaLabel=AppLocale.Text("更新公告"),
            IsExpandedChanged=value=>{
                homeNotesExpanded.Value=value;
                if(value&&!NeoApplication.CaptureTest&&string.IsNullOrWhiteSpace(migrationUpdateStatus.Peek()))_=CheckMigrationUpdates();
            },
            Expanding=()=>{if(!NeoApplication.CaptureTest&&string.IsNullOrWhiteSpace(migrationUpdateStatus.Peek()))_=CheckMigrationUpdates();},
            Content=homeNotesExpanded.Value?HomeReleaseNotesContent():null,Padding=10
        };
    }
    Node HomeReleaseNotesContent()
    {
        _=migrationUpdateRevision.Value;
        var list=new List<Node>();
        if(migrationReleaseVersion.Value is {} version)list.Add(RawText("NeoBPSys.AwAUI "+version,"heading"));
        if(migrationReleaseNotes.Value is {} markdown && !string.IsNullOrWhiteSpace(markdown))
        {
            foreach(var line in markdown.Replace("\r\n","\n").Split('\n').Take(300))
            {
                // Interpret headings and ordinary bullet lines as plain text. No executable HTML,
                // arbitrary image loading, or automatic link navigation from a remote manifest.
                var raw=line.Trim();if(raw.Length==0)continue;
                if(raw.StartsWith("# ",StringComparison.Ordinal))list.Add(RawText(raw[2..],"heading"));
                else if(raw.StartsWith("## ",StringComparison.Ordinal))list.Add(RawText(raw[3..],"title"));
                else if(raw.StartsWith("- ",StringComparison.Ordinal)||raw.StartsWith("* ",StringComparison.Ordinal))
                    list.Add(RawText("• "+raw[2..]));
                else list.Add(RawText(raw));
            }
            foreach(var link in FindAnnouncementLinks(markdown).Take(10))
                list.Add(Btn("查看链接："+link.Host,()=>Confirm("打开外部链接",link.AbsoluteUri,()=>_=Platform.Launcher.LaunchUriAsync(link))));
        }
        else list.Add(Tx(string.IsNullOrWhiteSpace(migrationUpdateStatus.Value)?"暂无发布说明。可检查本迁移版的发布源。":migrationUpdateStatus.Value,"subtitle"));
        if(migrationUpdateNotes is {} uri)list.Add(Btn("完整更新说明",()=>Confirm("打开外部链接",uri.AbsoluteUri,()=>_=Platform.Launcher.LaunchUriAsync(uri))));
        list.Add(Row(Btn(migrationUpdateBusy.Value?"检查中…":"检查本版更新",()=>{if(!NeoApplication.CaptureTest)_=CheckMigrationUpdates();}),Btn("更新管理",()=>{if(!NeoApplication.CaptureTest)OpenMigrationUpdateCheck();})));
        return Styled("column","max-height:240px;overflow-y:auto;",list.ToArray());
    }
}
