using AwAUI;
using AwAUI.UI;
using NeoBPSys.AwAUI.Plugins.GameStopwatch;
using neo_bpsys_wpf.Core;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly State<bool> extensionWebRenderer=new(true),extensionTeamJsonMaker=new(true),extensionStopwatch=new(true),extensionMotionStudio=new(true),extensionViewer3D=new(true);
    readonly State<string> selectedExtension=new("");
    readonly State<bool> extensionChanging=new(false);
    GameStopwatchModule? stopwatchModule;
    internal bool TeamJsonMakerExtensionEnabled=>extensionTeamJsonMaker.Value;
    internal bool MotionStudioExtensionEnabled=>extensionMotionStudio.Value;
    internal bool Viewer3DExtensionEnabled=>extensionViewer3D.Value;
    internal bool GameStopwatchExtensionEnabled=>extensionStopwatch.Value;
    sealed record StaticExtension(string Id,string Title,string Description,string Glyph,State<bool> Enabled,Func<Node> Page,Func<Task> Disable);
    void LoadExtensionSettings(){
        extensionWebRenderer.Value=settings.ExtensionWebRendererEnabled;
        extensionTeamJsonMaker.Value=settings.ExtensionTeamJsonMakerEnabled;
        extensionStopwatch.Value=settings.ExtensionGameStopwatchEnabled;
        extensionMotionStudio.Value=settings.ExtensionMotionStudioEnabled;
        extensionViewer3D.Value=settings.ExtensionViewer3DEnabled;
    }
    void PersistExtensionSettings(){
        settings.ExtensionWebRendererEnabled=extensionWebRenderer.Peek();
        settings.ExtensionTeamJsonMakerEnabled=extensionTeamJsonMaker.Peek();
        settings.ExtensionGameStopwatchEnabled=extensionStopwatch.Peek();
        settings.ExtensionMotionStudioEnabled=extensionMotionStudio.Peek();
        settings.ExtensionViewer3DEnabled=extensionViewer3D.Peek();
        if(NeoApplication.CaptureTest){
            Directory.CreateDirectory(AppConstants.AppDataPath);
            WriteOwnSettingsAtomic(Path.Combine(AppConstants.AppDataPath,"Settings.json"),GameJson.WriteSettings(settings));
        }else PersistSettings();
    }
    GameStopwatchModule GetStopwatch()=>stopwatchModule??=new(Path.Combine(AppConstants.AppDataPath,"PluginConfigs","neo_bpsys_wpf.GameStopwatch","Settings.json"),NeoApplication.CaptureTest);
    void CloseGameStopwatch(){stopwatchModule?.Dispose();stopwatchModule=null;}


    List<StaticExtension> GetExtensions(){
        var items=new List<StaticExtension>{
            new("web","Web Renderer","将前台窗口作为浏览器直播源输出至 OBS。","\uE774",extensionWebRenderer,WebStreamingCard,DisableWebExtension),
            new("teams","队伍 JSON 导入文件制作","制作原版兼容的队伍、成员、头像、配色数据文件。","\uE716",extensionTeamJsonMaker,TeamJsonMakerPage,()=>{CloseTeamJsonMaker();return Task.CompletedTask;}),
            new("stopwatch","比赛秒表","支持独立透明计时窗口、字体和颜色，可作为直播画面。","\uE916",extensionStopwatch,()=>GetStopwatch().CreateSettingsPage(locale.Value),()=>{CloseGameStopwatch();return Task.CompletedTask;})
        };
        items.Add(new("motion","Motion Studio","动作工作室：19 个预设、事件与行为图、预览和历史备份。","\uE8A5",extensionMotionStudio,()=>Card("Motion Studio",Tx("在独立窗口中编辑当前直播布局的动画行为。"),Btn("打开动作工作室",OpenMotionStudio)),()=>{CloseMotionStudio();return Task.CompletedTask;}));
        items.Add(new("viewer3d","3DViewerIDV","三维角色与场景直播，支持原版 GLB 舞台、灯光、相机及关键帧编辑。","\uE7B8",extensionViewer3D,Viewer3DPage,CloseViewer3DAsync));
        return items;
    }
    async Task DisableWebExtension(){
        if(frontManageTab.Peek()==2)GoFrontTab(0,false);
        if(webStartCancellation is {} pending)pending.Cancel();
        while(webStartCancellation is not null||webStopping)await Task.Delay(25);
        await StopWebStream();
    }
    async Task SetExtension(StaticExtension entry,bool enabled){
        if(extensionChanging.Peek()||entry.Enabled.Peek()==enabled)return;
        extensionChanging.Value=true;
        try{
            entry.Enabled.Value=enabled;
            if(!enabled){
                if(selectedExtension.Peek()==entry.Id)selectedExtension.Value="";
                await entry.Disable();
            }
            PersistExtensionSettings();Refresh();
        }catch(Exception ex){Report(ex.Message);}
        finally{extensionChanging.Value=false;}
    }
    void DisposeStaticExtensions(){
        CloseTeamJsonMaker();CloseGameStopwatch();CloseMotionStudio();CloseViewer3D();
    }
    Node ExtensionsPage(){
        var chosen=selectedExtension.Value;var busy=extensionChanging.Value;var items=GetExtensions();
        var entry=items.FirstOrDefault(x=>x.Id==chosen&&x.Enabled.Value);
        if(entry is not null)return Box("column",Row(Btn("返回扩展",()=>selectedExtension.Value=""),RawText(entry.Title,"title")),entry.Page());
        return Box("column",[Tx("扩展","heading"),Tx("内置静态扩展可独立开启或关闭；停用时关闭相关窗口和服务，保留设置。","subtitle"),
            ..items.Select(item=>(Node)Card(item.Title,
                Row(new F.FontIcon{Glyph=item.Glyph,Size=24},Tx(item.Description,"subtitle"),new Div{Style="flex:1;"},
                    new F.ToggleSwitch{Id="ExtensionToggle-"+item.Id,IsOn=item.Enabled.Value,OnContent=AppLocale.Text("开启"),OffContent=AppLocale.Text("关闭"),IsEnabled=!busy,IsOnChanged=v=>_=SetExtension(item,v)},
                    new F.Button("打开",_=>selectedExtension.Value=item.Id){Id="ExtensionOpen-"+item.Id,IsEnabled=item.Enabled.Value&&!busy}))).ToArray()]);
    }
}