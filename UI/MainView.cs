using AwAUI;
using AwAUI.UI;
using AwAUI.Controls;
using AwAUI.Icons.Lucide;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Helpers;
using neo_bpsys_wpf.Core.Services;
using System.Xml.Linq;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView : Component
{
    public static string InitialPage="home";
    readonly State<string> page=new(InitialPage), notice=new(""), locale=new("zh-CN");
    readonly State<bool> dark=new(false), pane=new(true), isBo3=new(false), allowReselect=new(false), recordGlobal=new(true);
    readonly State<int> revision=new(0), viewportW=new(1010),viewportH=new(800),timerValue=new(0),guidanceStep=new(-1);
    readonly State<string> timerInput=new("30");
    readonly PortableSharedDataService shared;
    readonly PortableGameGuidanceService guidance;
    readonly PortableMatchScoreService scoreService;
    Team home=>shared.HomeTeam; Team away=>shared.AwayTeam;
    Game game=>shared.CurrentGame;
    Dictionary<string,Character> characters = new();
    Func<Node>? modalContent;
    readonly State<bool> modalOpen=new(false);
    Action? frontChanged;

    static string ResolveFolder(string name){
       var path=Path.Combine(AppContext.BaseDirectory,name);
       if(Directory.Exists(path))return path;
       for(var d=new DirectoryInfo(AppContext.BaseDirectory);d is not null;d=d.Parent){path=Path.Combine(d.FullName,"reference","neo-bpsys-wpf",name);if(Directory.Exists(path))return path;}
       return Path.Combine(AppContext.BaseDirectory,name);
    }
    internal static string ResourceRoot=>ResolveFolder("Resources");
    internal static string AssetRoot=>ResolveFolder("Assets");
    public MainView(){
       ImageHelper.ResourceRoot=ResourceRoot;
       LoadSettings();AppLocale.Load(ResolveFolder("Locales"),locale.Value);
       shared=new PortableSharedDataService(settings,ResourceRoot,action=>Root?.Host?.Dispatcher?.Post(action),Report);
       scoreService=new PortableMatchScoreService(shared);
       guidance=new PortableGameGuidanceService(shared,Path.Combine(Path.GetDirectoryName(ResourceRoot)!,"GameRule.json"),NavigateGuidanceAction,Report,key=>AppLocale.Key(key,key));
       shared.CountDownValueChanged+=(_,_)=>{timerValue.Value=shared.CountDownRemainingSeconds;frontChanged?.Invoke();};
       shared.CurrentGameChanged+=(_,_)=>Refresh();
       shared.GameProgressChanged+=(_,_)=>Refresh();
       shared.BanCountChanged+=(_,_)=>Refresh();
       guidance.GuidanceStateChanged+=(_,_)=>{guidanceStep.Value=guidance.GetRuntimeSnapshot().IsStarted?guidance.GetRuntimeSnapshot().CurrentStepIndex:-1;Refresh();};
       guidance.GuidanceStepChanged+=(_,_)=>{guidanceStep.Value=guidance.GetRuntimeSnapshot().CurrentStepIndex;Refresh();};
       try{var file=Path.Combine(ResourceRoot,"data","CharacterList.json");characters=GameJson.ReadCharacters(File.ReadAllText(file));}
       catch(Exception ex){notice.Value="角色资源读取失败："+ex.Message;}
    }
    bool IsBo3()=>isBo3.Value;
    void Refresh(){revision.Value++;frontChanged?.Invoke();}
    void Report(string text){notice.Value=text;}
    void Go(string target){page.Value=target;notice.Value="";}
    void ShowModal(Func<Node> content){modalContent=content;modalOpen.Value=true;}
    void CloseModal(){modalOpen.Value=false;modalContent=null;}
    void Confirm(string title, string description,Action confirm)=>ShowModal(()=>Box("column",Tx(title,"heading"),Tx(description),Row(Btn("取消",CloseModal),Btn("确认",()=>{CloseModal();confirm();},"btn btn-primary"))));
    protected override void OnMount(){
       if(Root is {} root){root.LayoutCompleted+=ResizeLayout;}
       if(HostWindow is {} win)win.NonClientHitTest=TitleHitTest;
       ImageHelper.DispatchToUi=action=>Root?.Host?.Dispatcher?.Post(action);
    }
    protected override void OnUnmount(){
       bpCancellation?.Cancel(); scoreService.Dispose(); shared.Dispose(); _=StopWebStream(); foreach(var window in frontWindows.Values.ToArray())try{window.Close();}catch{} frontWindows.Clear();
       if(Root is {} root)root.LayoutCompleted-=ResizeLayout;
       if(HostWindow is {} win)win.NonClientHitTest=null;
       ImageHelper.DispatchToUi=null;
    }
    void ResizeLayout(UIRoot root){if(root.Host is not {} host)return;var size=host.Window.ClientSize;
       int w=(int)Math.Round(size.Width),h=(int)Math.Round(size.Height);if(w>0&&h>0){if(viewportW.Value!=w)viewportW.Value=w;if(viewportH.Value!=h)viewportH.Value=h;}}
    WindowHitTestKind TitleHitTest(Point point){
       if(HostWindow?.IsMaximized!=true){
         bool l=point.X<6,r=point.X>=viewportW.Value-6,t=point.Y<6,b=point.Y>=viewportH.Value-6;
         if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;
         if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;
         if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;
       }
       if(!modalOpen.Value&&point.Y<35&&point.X<viewportW.Value-180)return WindowHitTestKind.Caption;
       return WindowHitTestKind.Client;
    }
    static Text Tx(string t,string? cls=null)=>new(AppLocale.Text(t)){Class=cls};
    static Div Box(string cls,params Node[] list)=>new(){Class=cls,Children=[..list]};
    static Div Styled(string cls,string style,params Node[] list)=>new(){Class=cls,Style=style,Children=[..list]};
    static Div Btn(string title,Action click,string cls="btn")=>new(){Class=cls,OnClick=_=>click(),Children=[Tx(title)]};
    static Div Row(params Node[] nodes)=>Box("row",nodes);
    static Div Card(string title,params Node[] nodes)=>Box("card",new Node[]{Tx(title,"title")}.Concat(nodes).ToArray());
    static TextBox Field(string text,Action<string> change,string style="")=>new(){Class="field",Style=style,Text=text,TextChanged=change};
    static Node Pic(string? path,float w,float h,string fit="contain"){
        if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))return Styled("avatar",$"width:{w.ToString(CultureInfo.InvariantCulture)}px;height:{h.ToString(CultureInfo.InvariantCulture)}px;",Tx("—","subtitle"));
        return new Image{Source=ImageSource.FromFile(path),Width=w,Height=h,Style=$"object-fit:{fit};"};
    }
    static Node IconNode(string key){
      string glyph=key switch {"home"=>"\uE80F","team"=>"\uE716","map"=>"\uE707","banhun"=>"\uE711","bansur"=>"\uE711","pick"=>"\uE73E","talent"=>"\uE734","score"=>"\uECA7","data"=>"\uE9D9","front"=>"\uE7F4","smartbp"=>"\uE721","settings"=>"\uE713",_=>"\uE946"};
      return new Text(glyph){Style="font-family:Segoe Fluent Icons;font-size:18px;width:24px;"};
    }
    static readonly (string Id,string Label)[] Navigation=[("home","启动页"),("team","队员管理"),("map","地图BP"),("banhun","禁用监管者"),("bansur","禁用求生者"),("pick","选择角色"),("talent","天赋及辅助特质"),("score","比分"),("data","赛后数据"),("front","前台管理"),("smartbp","SmartBP"),("settings","设置")];
    protected override Node Build(){
       _=revision.Value; var width=viewportW.Value;var height=viewportH.Value;
       Node content=Box(page.Value=="home"||!pageAnimations.Value?"content":"content page-in",PageContent());
       var children=new List<Node>{TitleBar(),GlobalStrip(),Box("content-shell",NavigationView(),content)};
       if(!string.IsNullOrWhiteSpace(notice.Value))children.Insert(2,Styled("notice","margin:1px 10px;",Row(Tx(notice.Value),Btn("关闭",()=>notice.Value=""))));
       if(modalOpen.Value&&modalContent is {} make)children.Add(Styled("modal-back",$"width:{width}px;height:{height}px;",Box("modal",make())));
       return Styled(dark.Value?"app app-dark":"app",$"width:{width}px;height:{height}px;",children.ToArray());
    }
    Node TitleBar()=>Box("titlebar",Pic(Path.Combine(AssetRoot,"icon.png"),25,25),Tx("后台管理"),Box("grow"),
       Btn(dark.Value?"☀":"☾",()=>dark.Value=!dark.Value,"caption-button"),
       Btn("—",()=>HostWindow?.Minimize(),"caption-button"),
       Btn("□",()=>HostWindow?.ToggleMaximize(),"caption-button"),
       Btn("×",()=>Confirm("退出","是否确认退出？",()=>HostWindow?.Close()),"caption-button caption-close"));
    Node NavigationView()=>Box(pane.Value?"nav":"nav nav-compact",
       new Node[]{Btn("☰",()=>pane.Value=!pane.Value,"nav-item")}.Concat(Navigation.Select(entry=>
         new Div{Key=entry.Id,Class=page.Value==entry.Id?"nav-item nav-item-active":"nav-item",
         OnClick=_=>Go(entry.Id),Children=page.Value==entry.Id
           ? [Box("nav-marker"),IconNode(entry.Id),pane.Value?Tx(entry.Label):Box("grow")]
           : [IconNode(entry.Id),pane.Value?Tx(entry.Label):Box("grow")]})).ToArray());
    Node GlobalStrip(){
       var summary=Box("card summary",Row(Tx("当前求生者队伍："),Tx(game.SurTeam.Name)),Row(Btn("⇅ 交换阵营",()=>{game.Swap();Refresh();})),Row(Tx("当前监管者队伍："),Tx(game.HunTeam.Name)));
       var countdown=Box("card timer",Tx("倒计时"),Row(Field(timerInput.Value,s=>timerInput.Value=s,"width:100px;"),Btn("▷ 开始",StartTimer),Btn("■ 停止",StopTimer),Tx("预览："),Tx(timerValue.Value.ToString(CultureInfo.InvariantCulture))));
       var format=Box("card",Row(Tx("赛制："),Btn("BO5",()=>ChangeMode(false),!isBo3.Value?"btn btn-primary":"btn"),Btn("BO3",()=>ChangeMode(true),isBo3.Value?"btn btn-primary":"btn")));
       var progress=Row(Tx("对局进程："),Btn(ProgressName(game.GameProgress)+" ▾",OpenProgress),Btn("下一局（重置）",()=>{if(skipNextConfirm.Value)NewRound();else Confirm("重置当前对局","保留队伍、地图及总体比分，创建同进度的新对局。",NewRound);}));
       var guidanceControls=guidanceStep.Value<0?Row(Btn("开始对局引导",()=>_ = RunGuidance(0))):Row(Btn("上一步",()=>_ = RunGuidance(-1)),Btn("下一步",()=>_ = RunGuidance(1)),Btn("结束引导",()=>guidance.StopGuidance()),Tx($"当前步骤：{guidanceStep.Value+1}"));
       return Box("global",summary,countdown,Btn("保存当前对局状态",()=>_ = SaveGame()),Btn("导入对局状态",()=>_ = ImportGame()),format,progress,guidanceControls);
    }
    Node PageContent()=>page.Value switch {
       "team"=>TeamPage(),"map"=>MapPage(),"banhun"=>BanPage(Camp.Hun),"bansur"=>BanPage(Camp.Sur),"pick"=>PickPage(),
       "talent"=>TalentPage(),"score"=>ScorePage(),"data"=>GameDataPage(),"front"=>FrontPage(),"smartbp"=>SmartBpPage(),"settings"=>SettingsPage(),_=>HomePage()
    };
    Node HomePage()=>Box("column",
       Styled("hero","height:196px;",new Image{Source=ImageSource.FromFile(Path.Combine(AssetRoot,"HomePageHeader.png")),Style="position:absolute;left:0;top:0;width:100%;height:100%;object-fit:cover;"},
          Box("hero-info",Tx("neo-bpsys-wpf","hero-title"),Tx("新一代的第五人格BP软件","hero-desc"),Row(Btn("前往官网",()=>_ = Platform.Launcher.LaunchUriAsync(new Uri("https://bpsys.plfjy.top/"))),Btn("查看文档",()=>_ = Platform.Launcher.LaunchUriAsync(new Uri("https://docs.bpsys.plfjy.top/")))))),
       Card("更新日志",Tx("AwAUI 原生迁移 · 上游版本 3.2.7","subtitle"),Tx("保留原版比赛状态模型、资源与前台布局文件。"),Tx("GPL-3.0 · Made by 零风PLFJY","subtitle")));
    string ProgressName(GameProgress p){int value=(int)p;if(value<0)return "自由对局";if(value>=10)return $"第5局加赛{(value%2==0?"上":"下")}半";if(isBo3.Value&&value>=6)return $"第3局加赛{(value%2==0?"上":"下")}半";return $"第{value/2+1}局{(value%2==0?"上":"下")}半";}
    void OpenProgress()=>ShowModal(()=>Box("column",Tx("对局进程","heading"),Row(Enumerable.Range(-1,isBo3.Value?9:13).Select(i=>Btn(ProgressName((GameProgress)i),()=>{game.GameProgress=(GameProgress)i;CloseModal();Refresh();})).ToArray()),Btn("取消",CloseModal)));
    void ChangeMode(bool value){if(isBo3.Value==value)return;Confirm("切换赛制","切换 BO3/BO5 会更新当前比分显示模式。",()=>{isBo3.Value=value;shared.IsBo3Mode=value;if(value&&(int)game.GameProgress>7)game.GameProgress=GameProgress.Free;scoreService.RefreshCurrentProgress();Refresh();});}
    void NewRound(){shared.NewGame();Refresh();}
    void StartTimer(){if(!int.TryParse(timerInput.Value,out var sec)||sec<1||sec>3600){Report("倒计时需为1–3600秒。");return;}shared.TimerStart(sec);}
    void StopTimer()=>shared.TimerStop();
    async Task RunGuidance(int delta){try{string? result=delta==0?await guidance.StartGuidance():delta<0?await guidance.PrevStepAsync():await guidance.NextStepAsync();if(!string.IsNullOrEmpty(result))Report(result);Refresh();}catch(Exception ex){Report(ex.Message);}}
    void NavigateGuidanceAction(GameAction action){
      var snap=guidance.GetRuntimeSnapshot();
      if(snap.CurrentIndexes.Count>0)bpSlot.Value=snap.CurrentIndexes[0];
      switch(action){
      case GameAction.BanMap: case GameAction.PickMap:case GameAction.PickCamp:Go("map");break;
      case GameAction.BanSur:globalBanView.Value=false;Go("bansur");break;
      case GameAction.BanHun:globalBanView.Value=false;Go("banhun");break;
      case GameAction.PickSur:pickCamp.Value=0;Go("pick");break;
      case GameAction.PickHun:pickCamp.Value=1;Go("pick");break;
      case GameAction.PickHunTalent:case GameAction.PickSurTalent:Go("talent");break;
      case GameAction.DistributeChara:Go("pick");break;
      }
    }
    async Task SaveGame(){try{string? dir=customSaveDir.Value;if(string.IsNullOrWhiteSpace(dir)){var result=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="选择对局状态保存文件夹"});if(!result.IsOk||result.Value is null)return;dir=result.Value.Path;}if(string.IsNullOrWhiteSpace(dir))throw new InvalidOperationException("请选择本地目录");
      var target=Path.Combine(dir,$"{game.StartTime:yyyy-MM-dd-HH-mm-ss}.json");if(File.Exists(target))target=Path.Combine(dir,$"{game.StartTime:yyyy-MM-dd-HH-mm-ss}-{Guid.NewGuid():N}.json");await File.WriteAllTextAsync(target,GameJson.WriteGame(game));Report("已保存 "+target);}catch(Exception ex){Report("保存失败："+ex.Message);}}
    async Task ImportGame(){try{var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入原版对局状态 JSON",AllowMultiple=false});if(!result.IsOk||result.Value?.FirstOrDefault() is not {} file)return;
       await using var stream=await file.OpenReadAsync();using var reader=new StreamReader(stream);var imported=GameJson.ReadGame(await reader.ReadToEndAsync());if(imported.SurTeam.Camp==imported.HunTeam.Camp)throw new InvalidDataException("阵营无效");
       Confirm("导入对局状态","将替换此程序当前内存中的对局，不会修改原文件。",()=>_ = ImportValidatedGame(imported));
       }catch(Exception ex){Report("导入失败："+ex.Message);}}
    async Task ImportValidatedGame(Game imported){
      try{var dir=AppConstants.AppTempPath;Directory.CreateDirectory(dir);var temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".json");await File.WriteAllTextAsync(temp,GameJson.WriteGame(imported));try{await shared.ImportGameAsync(temp);}finally{File.Delete(temp);}Refresh();Report("已导入对局。");}catch(Exception ex){Report("导入失败："+ex.Message);}
    }
}




