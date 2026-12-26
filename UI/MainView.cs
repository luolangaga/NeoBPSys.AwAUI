using NeoBPSys.AwAUI.Frontend;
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
    readonly State<bool> dark=new(AwA.FluentUI.SystemAppearance.Current().IsDark), pane=new(true), isBo3=new(false), allowReselect=new(false), recordGlobal=new(true);
    readonly State<int> revision=new(0), viewportW=new(1010),viewportH=new(800),timerValue=new(0),guidanceStep=new(-1);
    readonly State<string> timerInput=new("30");
    readonly PortableSharedDataService liveShared;
    PortableSharedDataService shared=>originalTourActive?tourSandbox!.Shared:liveShared;
    readonly PortableGameGuidanceService liveGuidance;
    PortableGameGuidanceService guidance=>originalTourActive?isolatedTourGuidance!:liveGuidance;
    readonly PortableMatchScoreService liveScoreService;
    PortableMatchScoreService scoreService=>originalTourActive?tourSandbox!.Score:liveScoreService;
    readonly PortableCharacterSelectionService liveSelection;
    PortableCharacterSelectionService selection=>originalTourActive?tourSandbox!.Selection:liveSelection;
    readonly PortableFrontedCharacterTransitionQueue characterTransitions;
    readonly PortableMatchArchiveService liveArchive;
    PortableMatchArchiveService archive=>originalTourActive?isolatedTourArchive!:liveArchive;
    Team home=>shared.HomeTeam; Team away=>shared.AwayTeam;
    Game game=>shared.CurrentGame;
    Dictionary<string,Character> characters = new();
    Func<Node>? modalContent;
    readonly State<bool> modalOpen=new(false);
    Action? liveFrontChanged;
    Action? frontChanged{get=>originalTourActive?isolatedTourFrontChanged:liveFrontChanged;set{if(originalTourActive)isolatedTourFrontChanged=value;else liveFrontChanged=value;}}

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
       LoadSettings();LoadExtensionSettings();RestoreFrontPackage();locale.Value=PortableLanguagePolicy.DisplayLanguage(settings.CultureInfo);AppLocale.Load(ResolveFolder("Locales"),locale.Value);
       liveShared=new PortableSharedDataService(settings,ResourceRoot,action=>Root?.Host?.Dispatcher?.Post(action),Report);
       characterTransitions=new PortableFrontedCharacterTransitionQueue(shared,RunQueuedCharacterTransitionAsync,ResolveActiveCharacterBehaviorGuid,action=>{if(Root?.Host?.Dispatcher is {} dispatcher)dispatcher.Post(action);else action();},ex=>Report(ex.Message));
       characterTransitions.Changed+=()=>{if(!OriginalTourActive)liveFrontChanged?.Invoke();};
       liveScoreService=new PortableMatchScoreService(shared); liveSelection=new PortableCharacterSelectionService(shared,characterTransitions); liveArchive=new PortableMatchArchiveService(shared);
       liveGuidance=new PortableGameGuidanceService(shared,Path.Combine(Path.GetDirectoryName(ResourceRoot)!,"GameRule.json"),NavigateGuidanceAction,Report,key=>AppLocale.Key(key,key));
       SubscribeMotionBehaviorEvents();
       ReloadCharacters();
    }
    void ReloadCharacters(){characters=shared.SurCharaDict.Concat(shared.HunCharaDict).ToDictionary(e=>e.Key,e=>e.Value,StringComparer.Ordinal);}
    void PublishBehavior(string eventType,IReadOnlyDictionary<string,object?> data){
      NeoBPSys.AwAUI.Frontend.FrontedBehaviorRuntime.Publish(eventType,data,"AwAUI");
      if(!OriginalTourActive)_=WebDispatchNativeBehaviorAsync(eventType,data,"AwAUI");
    }
    bool IsBo3()=>isBo3.Value;
    void Refresh(){revision.Value++;frontChanged?.Invoke();}
    void Report(string text){notice.Value=text;if(originalTourRunMode&&originalStepWaiting.Peek()){originalStepError.Value=text;tourRevision.Value++;Root?.RequestAfterLayout(()=>{if(Root is {} r)OriginalStepMeasure(r);});}}
    void ApplyTheme(){if(Root is {} root)global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(root,dark.Value?global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark:global::AwAUI.Themes.Fluent.FluentThemeVariant.Light);}
    void ToggleTheme()=>SetSettingsTheme(!dark.Peek());
    readonly State<bool> pinned=new(false);
    bool pinInFlight;
    async void TogglePin(){
      if(pinInFlight||HostWindow is not {} win||Root?.Host?.Dispatcher is not {} dispatcher)return;
      pinInFlight=true;bool desired=!NativeWindowActions.ReadTopmost(win);
      try{
        for(int attempt=0;attempt<3;attempt++){
          // Complete pointer-up / native capture before asking Windows to reorder our own window.
          await Task.Delay(60).ConfigureAwait(false);var t=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
          dispatcher.Post(()=>{if(win.IsClosed){t.TrySetResult(false);return;}try{bool ok=NativeWindowActions.SetTopmost(win,desired,out bool actual);pinned.Value=actual;t.TrySetResult(ok);}catch(Exception ex){t.TrySetException(ex);}});
          if(await t.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false))return;
        }
        dispatcher.Post(()=>Report("窗口置顶状态未能设置，请重试。"));
      }catch(Exception ex){dispatcher.Post(()=>Report(ex.Message));}
      finally{dispatcher.Post(()=>pinInFlight=false);}
    }
    void Go(string target,bool animate=true){OnPostGameNavigating(target);GoBackendFrame(target,animate);notice.Value="";}
    NativePromptDialogs.Prompt? nativePromptDialog;
    void ShowModal(Func<Node> content){nativePromptDialog=null;OnPostGameModalOpening(content);CaptureClassicModalOwner();modalContent=content;if(modalOpen.Peek())revision.Value++;else modalOpen.Value=true;}
    void ShowNativePrompt(NativePromptDialogs.Prompt prompt)
    {
        ShowModal(()=>new Fragment());
        nativePromptDialog=prompt;
        revision.Value++;
    }
    void ShowNativePrompt(string title,string description,string primaryText,string closeText,Action onPrimary,string primaryId="ConfirmAcceptButton",string closeId="ConfirmCancelButton",string? secondaryText=null,Action? onSecondary=null,string? secondaryId=null)
        =>ShowNativePrompt(new NativePromptDialogs.Prompt{Title=title,Content=Tx(description),PrimaryText=primaryText,CloseText=closeText,OnPrimary=onPrimary,PrimaryId=primaryId,CloseId=closeId,SecondaryText=secondaryText,OnSecondary=onSecondary,SecondaryId=secondaryId});
    void CloseModal(){OnPostGameModalClosed();modalOpen.Value=false;Root?.Host?.Dispatcher?.Post(ProcessPendingBpuiActivation);}
    void Confirm(string title, string description,Action confirm)=>ShowNativePrompt(title,description,"确认","取消",confirm);
    protected override void OnMount(){
       if(Root is {} root){root.LayoutCompleted+=ResizeLayout;root.LayoutCompleted+=OnTourLayoutCompleted;root.LayoutCompleted+=StampBackendNavigationIds;if(root.Host is {} host){AwA.FluentUI.FluentControls.UseFluentUI(host);ApplyTheme();}}
       if(HostWindow is {} win){win.NonClientHitTest=TitleHitTest;win.ClosingRequested+=OnPrimaryClosingRequested;}
       ImageHelper.DispatchToUi=action=>Root?.Host?.Dispatcher?.Post(action); Root?.Host?.Dispatcher?.Post(HandlePackageActivation); _=InitializeAnnouncementCache(); _=InitializeProductTourAsync(); BeginHostInputProof(); BeginSmartBpInputProof(); BeginModalWorkflowProof(); BeginClassicStartupProof(); BeginFrontLayoutWebProof();BeginStaticExtensionProof(); BeginShellPolishProof(); BeginTeamNameTourProof(); BeginMigrationPolishProof();
    }
    protected override void OnUnmount(){CancelPostGameRecognition();
       bpCancellation?.Cancel(); previewCaptureCancel?.Cancel(); forceSyncCancel?.Cancel(); DisposeBpuiActivation(); DisposeTourSpotlight(); DisposeProductTour(); characterTransitions.Dispose(); CloseClassicWindows(); liveScoreService.Dispose(); liveShared.Dispose(); DisposeStaticExtensions(); _=StopWebStream(); foreach(var window in frontWindows.Values.ToArray())try{FrontedWindowHost.Close(window);}catch{} frontWindows.Clear();
       if(Root is {} root){root.LayoutCompleted-=ResizeLayout;root.LayoutCompleted-=OnTourLayoutCompleted;root.LayoutCompleted-=StampBackendNavigationIds;}
       if(HostWindow is {} win){win.NonClientHitTest=null;win.ClosingRequested-=OnPrimaryClosingRequested;}
       ImageHelper.DispatchToUi=null;
    }
    void ResizeLayout(UIRoot root){if(root.Host is not {} host)return;var size=host.Window.ClientSize;
       int w=(int)Math.Round(size.Width),h=(int)Math.Round(size.Height);if(w>0&&h>0){if(viewportW.Value!=w)viewportW.Value=w;if(viewportH.Value!=h)viewportH.Value=h;}}
    WindowHitTestKind TitleHitTest(Point point){
       var size=HostWindow?.Host?.Window.ClientSize;double clientWidth=size is {} live&&live.Width>0?live.Width:viewportW.Peek();double clientHeight=size is {} current&&current.Height>0?current.Height:viewportH.Peek();
       if(HostWindow?.IsMaximized!=true){
         bool l=point.X<6,r=point.X>=clientWidth-6,t=point.Y<6,b=point.Y>=clientHeight-6;
         if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;
         if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;
         if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;
       }
       if(!modalOpen.Value&&!primaryExitDialogOpen.Value&&point.Y<35)
       {
          if(TitleToolbarHit(point)||point.X>=clientWidth-209)return WindowHitTestKind.Client;
          return WindowHitTestKind.Caption;
       }
       return WindowHitTestKind.Client;
    }
    static Text Tx(string t,string? cls=null)=>new(AppLocale.Text(t)){Class=cls};
    static Text RawText(string? value,string? cls=null)=>new(value??string.Empty){Class=cls};
    static Div Box(string cls,params Node[] list)=>new(){Class=cls,Children=[..list]};
    static Div Styled(string cls,string style,params Node[] list)=>new(){Class=cls,Style=style,Children=[..list]};
    static AwA.FluentUI.Button Btn(string title,Action click,string cls="btn")=>new(AppLocale.Text(title),_=>click()){IsAccent=cls.Contains("primary",StringComparison.Ordinal),Class=cls=="btn"||cls=="btn btn-primary"?"":cls,IsSubtle=cls.Contains("subtle",StringComparison.Ordinal)};
    static Div CaptionBtn(string title,Action click,string cls)=>new(){Class=cls,OnClick=_=>click(),Children=[Tx(title)]};
    static Div Row(params Node[] nodes)=>Box("row",nodes);
    static Div Card(string title,params Node[] nodes)=>Box("card",new Node[]{Tx(title,"title")}.Concat(nodes).ToArray());
    static FrontedInputField Field(string text,Action<string> change,string style="")=>new(){Value=text,InputStyle=style,Changed=change};
    static Node Pic(string? path,float w,float h,string fit="contain"){
        if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))return Styled("avatar",$"width:{w.ToString(CultureInfo.InvariantCulture)}px;height:{h.ToString(CultureInfo.InvariantCulture)}px;",Tx("—","subtitle"));
        return new Image{Source=ImageSource.FromFile(path),Width=w,Height=h,Style=$"object-fit:{fit};"};
    }
    static Node AssetPic(AssetImage? asset,float width,float height,string fit="contain"){
       string w=width.ToString(CultureInfo.InvariantCulture),h=height.ToString(CultureInfo.InvariantCulture);
       if(asset is null||!File.Exists(asset.FilePath))return new Div{Style=$"width:{w}px;height:{h}px;flex-shrink:0;"};
       var children=new List<Node>{new Image{Source=ImageSource.FromFile(asset.FilePath),Style=$"width:100%;height:100%;object-fit:{fit};"+(asset.Grayscale?"filter:grayscale(100%);":"")}};
       if(asset.OverlayPath is {} overlay&&File.Exists(overlay))children.Add(new Image{Source=ImageSource.FromFile(overlay),Style="position:absolute;left:0;top:0;width:100%;height:100%;object-fit:fill;"});
       return new Div{Style=$"position:relative;width:{w}px;height:{h}px;flex-shrink:0;overflow:hidden;",Children=[..children]};
    }
    static string IconGlyph(string key)=>key switch {"home"=>"\uE80F","team"=>"\uE716","map"=>"\uE707","banhun"=>"\uE711","bansur"=>"\uE711","pick"=>"\uE73E","talent"=>"\uE734","score"=>"\uECA7","data"=>"\uE9D9","front"=>"\uE7F4","smartbp"=>"\uE721","extensions"=>"\uE74C","settings"=>"\uE713",_=>"\uE946"};
    static readonly (string Id,string Label)[] Navigation=[("home","启动页"),("team","队伍信息"),("map","地图禁选"),("banhun","禁用监管者"),("bansur","禁用求生者"),("pick","选择角色"),("talent","天赋特质"),("smartbp","智慧 BP"),("extensions","扩展"),("front","前台管理"),("score","比分"),("data","赛后数据"),("settings","设置")];
    AwA.FluentUI.NavigationViewItem[]? navItems;
    protected override Node Build(){
       _=revision.Value;var isModalOpen=modalOpen.Value;var pageId=page.Value;var usePageAnimation=pageAnimations.Value;var width=viewportW.Value;var height=viewportH.Value;
       Node? content=ClassicStartupRequested?null:BackendFrame();
       var children=ClassicStartupRequested?new List<Node>{TitleBar(),BuildClassicPrimaryShell()}:new List<Node>{TitleBar(),GlobalStrip(),NavigationPane(content!)};
       if(!string.IsNullOrWhiteSpace(notice.Value))children.Insert(ClassicStartupRequested?1:2,new AwA.FluentUI.InfoBar{IsOpen=true,Message=notice.Value,Severity=AwA.FluentUI.InfoBarSeverity.Informational,IsOpenChanged=open=>{if(!open)notice.Value="";}});
       if(ShouldRenderPrimaryModal&&nativePromptDialog is {} np)children.Add(NativePromptDialogs.Build(np,isModalOpen,open=>{if(!open){if(modalOpen.Peek())OnPostGameModalClosed();modalOpen.Value=false;}},()=>{CloseModal();},()=>Root,()=>{if(ReferenceEquals(nativePromptDialog,np)&&!modalOpen.Peek()){nativePromptDialog=null;modalContent=null;revision.Value++;}}));
       else if(ShouldRenderPrimaryModal&&modalContent is {} make)children.Add(new AwA.FluentUI.ContentDialog{IsOpen=isModalOpen,IsOpenChanged=open=>{if(!open)OnPostGameModalClosed();modalOpen.Value=open;},Closed=_=>{if(!modalOpen.Value){modalContent=null;revision.Value++;}},Content=make(),IsLightDismissEnabled=false,Width=Math.Min(720,width-48)});
       children.Add(PrimaryExitDialog());
       children.Add(BuildTourSpotlight());
       return Styled(dark.Value?"app app-dark":"app",$"width:{width}px;height:{height}px;",children.ToArray());
    }
    Node TitleBar()=>new AwA.FluentUI.FluentTitleBar{
       Height=35,Title=AppLocale.Text("后台管理"),IconSource=ImageSource.FromFile(BrandIconPath),
       IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",
       Content=new Div{Style="flex:1;"},RightHeader=TitleToolbar(),CaptionButtonWidth=36,WindowActions=new ConfirmedWindowActions(this)
    };
    Node TitleToolbar()=>new Div
    {
      Id="TitleChromeActions",Ref=titleToolbarRef,
      Style="height:35px;width:101px;min-width:101px;flex-shrink:0;display:flex;flex-direction:row;flex-wrap:nowrap;align-items:center;justify-content:flex-end;gap:0;z-index:1;",
      Children=[titleThemeSwitch??=new TitleThemeSwitch(this),
        new AwA.FluentUI.Button{Id="TitlePinButton",Children=[new AwA.FluentUI.SymbolIcon(pinned.Value?AwA.FluentUI.Symbol.UnPin:AwA.FluentUI.Symbol.Pin){Size=12}],AriaLabel="窗口置顶",Class="fwtb-button",IsSubtle=true,Style="width:36px;height:35px;",OnClick=_=>TogglePin()}]
    };
    sealed class ConfirmedWindowActions(MainView owner):AwA.FluentUI.IWindowActions{
       public bool IsMaximized=>owner.HostWindow?.IsMaximized??false;
       public bool IsActive=>owner.HostWindow?.Host?.Window.IsActive??true;
       public bool BeginDragMove()=>owner.HostWindow?.BeginDragMove()??false;
       public bool BeginDragResize(WindowResizeEdge edge)=>owner.HostWindow?.BeginDragResize(edge)??false;
       public bool ToggleMaximize()=>owner.HostWindow?.ToggleMaximize()??false;
       public bool Minimize()=>owner.HostWindow?.Minimize()??false;
       public void Close()=>owner.RequestPrimaryExit();
    }
    Node NavigationPane(Node content){
      navItems??=Navigation.Select(e=>new AwA.FluentUI.NavigationViewItem(e.Label,IconGlyph(e.Id)){Tag=e.Id}).ToArray();
      for(int i=0;i<navItems.Length;i++)navItems[i].Content=AppLocale.Text(Navigation[i].Label);
        return SettingsNavigationHost(content);
      }
    Node GlobalStrip(){
      var summary=Box("card summary",Row(Tx("当前求生者队伍："),RawText(game.SurTeam.Name)),
        Styled("row","justify-content:center;height:31px;",Btn("⇅ 交换阵营",()=>{game.Swap();Refresh();})),
        Row(Tx("当前监管者队伍："),RawText(game.HunTeam.Name)));
      var timerInputNode=new AwA.FluentUI.ComboBox("30","45","60","90","120","150","180"){Style="width:100px;max-width:100px;flex-shrink:0;height:36px;",IsEditable=true,IsTextSearchEnabled=false,Text=timerInput.Value,MaxDropDownHeight=150,PlaceholderText="倒计时秒数"};
      timerInputNode.TextChanged=value=>{timerInputNode.Text=value;timerInput.Value=value;};timerInputNode.SelectionChanged=value=>{string text=value?.ToString()??timerInput.Peek();timerInputNode.Text=text;timerInput.Value=text;};
      var countdown=Box("card timer",Tx("倒计时"),Styled("row","flex-wrap:nowrap;gap:10px;margin-top:12px;",timerInputNode,Btn("▷ 开始",StartTimer),Btn("□ 停止",StopTimer),new Text("预览："){Style="min-width:50px;white-space:nowrap;"},new Text(shared.RemainingSeconds){Style="min-width:24px;white-space:nowrap;"}));
      var format=Styled("card","width:312px;height:52px;padding:10px;justify-content:center;",Styled("row","flex-wrap:nowrap;gap:16px;",new Text("赛制："){Style="width:36px;min-width:36px;white-space:nowrap;"},new AwA.FluentUI.RadioButton("BO5"){GroupName="BoMode",IsChecked=!isBo3.Value,IsEnabled=!guidance.IsGuidanceStarted,Checked=()=>ChangeMode(false),Style="width:104px"},new AwA.FluentUI.RadioButton("BO3"){GroupName="BoMode",IsChecked=isBo3.Value,IsEnabled=!guidance.IsGuidanceStarted,Checked=()=>ChangeMode(true)}));
      var progress=new AwA.FluentUI.ComboBox(Enumerable.Range(-1,isBo3.Value?9:13).Select(i=>ProgressName((GameProgress)i)).ToArray()){Style="width:215px;height:36px;",MaxDropDownHeight=190,IsEnabled=!guidance.IsGuidanceStarted,SelectedIndex=(int)game.GameProgress+1,SelectedIndexChanged=i=>{if(i>=0){game.GameProgress=(GameProgress)(i-1);Refresh();if(game.GameProgress==GameProgress.Game1FirstHalf)OriginalTourSignal("GameProgressSelected.Bo1FirstHalf");}}};
      var nodes=new List<Node>{TourTarget(summary,"TeamSummaryCard"),countdown,Btn("▣ 保存当前对局状态",()=>_ = SaveGame()),Btn("▱ 导入对局信息",()=>_ = ImportGame()),format,Tx("对局进度："),TourTarget(progress,"GameProgressComboBox")};
      if(!guidance.IsGuidanceStarted)nodes.Add(TourTarget(Btn("开始对局引导",()=>_ = RunGuidance(0)),"StartGameGuidanceButton"));
      var next=Btn("▷ 下一局（重置）",OpenNextRound);next.IsEnabled=!guidance.IsGuidanceStarted&&!ocrAutoApply.Value;nodes.Add(TourTarget(next,"NextGameButton"));
      if(guidance.IsGuidanceStarted){nodes.Add(TourTarget(Tx("当前步骤："+(guidance.GetRuntimeSnapshot().CurrentAction is {} action?AppLocale.Key(action.ToString(),action.ToString()):"—"),"subtitle"),"CurrentGuidanceStepTextBlock"));nodes.Add(Btn("上一步",()=>_ = RunGuidance(-1)));nodes.Add(TourTarget(Btn("下一步",()=>_ = RunGuidance(1)),"NextGuidanceStepButton"));nodes.Add(TourTarget(Btn("结束引导",()=>guidance.StopGuidance()),"StopGameGuidanceButton"));}
      return Box("global",nodes.ToArray());
    }
    Node PageContent(string id)=>id switch {
       "team"=>TeamPage(),"map"=>MapPage(),"banhun"=>BanPage(Camp.Hun),"bansur"=>BanPage(Camp.Sur),"pick"=>PickPage(),
       "talent"=>TalentPage(),"score"=>ScorePage(),"data"=>GameDataPage(),"front"=>FrontPage(),"smartbp"=>SmartBpPage(),"extensions"=>ExtensionsPage(),"settings"=>SettingsPage(),_=>HomePage()
    };
    Node HomePage()=>Box("home-layout",
       Styled("hero",$"height:{Math.Max(120,(viewportW.Value-(pane.Value?200:48))*289d/810d).ToString(CultureInfo.InvariantCulture)}px;",new Image{Source=ImageSource.FromFile(Path.Combine(AssetRoot,"HomePageHeader.png")),Style="position:absolute;left:0;top:0;width:100%;height:100%;object-fit:contain;"},
          Box("hero-info",RawText("neo-bpsys-wpf","hero-title"),Tx("新一代的第五人格BP软件","hero-desc"),
              Styled("row hero-links","gap:8px;",HomeLink("前往官网","https://bpsys.plfjy.top/"),HomeLink("查看文档","https://docs.bpsys.plfjy.top/")))),
       Styled("home-notes","margin:10px;",HomeReleaseNotesExpander()),
       Styled("row","position:absolute;right:26px;bottom:22px;",AnnouncementBadge()));
    string ProgressName(GameProgress p){int value=(int)p;if(value<0)return "自由对局";if(value>=10)return $"第5局加赛{(value%2==0?"上":"下")}半";if(isBo3.Value&&value>=6)return $"第3局加赛{(value%2==0?"上":"下")}半";return $"第{value/2+1}局{(value%2==0?"上":"下")}半";}
    void OpenProgress()=>ShowModal(()=>Box("column",Tx("对局进程","heading"),Row(Enumerable.Range(-1,isBo3.Value?9:13).Select(i=>Btn(ProgressName((GameProgress)i),()=>{game.GameProgress=(GameProgress)i;CloseModal();Refresh();})).ToArray()),Btn("取消",CloseModal)));
    void ChangeMode(bool value){if(isBo3.Value==value)return;Confirm("切换赛制","切换 BO3/BO5 会更新当前比分显示模式。",()=>{isBo3.Value=value;shared.IsBo3Mode=value;if(value&&(int)game.GameProgress>7)game.GameProgress=GameProgress.Free;scoreService.RefreshCurrentProgress();Refresh();});}
    void NewRound(){shared.NewGame();Refresh();OriginalTourSignal("NewGameCreated");OriginalTourSignal("GameGuidance.NextGameClicked");}
    bool CanAdvanceRound()=>(int)game.GameProgress<(isBo3.Value?7:11);
    void AdvanceRound(){NewRound();if(CanAdvanceRound()){game.GameProgress=(GameProgress)((int)game.GameProgress+1);Refresh();}}
    void OpenNextRound(){if(guidance.IsGuidanceStarted||ocrAutoApply.Value)return;if(!OriginalTourActive&&skipNextConfirm.Value){AdvanceRound();return;}bool suppress=false;
        ShowNativePrompt(new NativePromptDialogs.Prompt{Title="开始下一局",Content=Box("column",Tx("是否重置并进入下一局？保留队伍、地图及整场比分。"),new AwA.FluentUI.CheckBox{Content="下次不再询问",IsChecked=false,IsCheckedChanged=v=>suppress=v==true}),PrimaryText="是",SecondaryText="仅重置",CloseText="点错了",IsPrimaryEnabled=CanAdvanceRound(),
            OnPrimary=()=>{if(suppress&&!OriginalTourActive){skipNextConfirm.Value=true;PersistSettings();}AdvanceRound();},
            OnSecondary=()=>{if(suppress&&!OriginalTourActive){skipNextConfirm.Value=true;PersistSettings();}NewRound();}});}
    void StartTimer(){if(!int.TryParse(timerInput.Value,out var sec)||sec<1||sec>3600){Report("倒计时需为1–3600秒。");return;}shared.TimerStart(sec);}
    void StopTimer()=>shared.TimerStop();
    async Task RunGuidance(int delta){try{int before=guidance.GetRuntimeSnapshot().CurrentStepIndex;string? result=delta==0?await guidance.StartGuidance():delta<0?await guidance.PrevStepAsync():await guidance.NextStepAsync();if(!string.IsNullOrEmpty(result))Report(result);Refresh();if(delta>0&&guidance.GetRuntimeSnapshot().CurrentStepIndex!=before)OriginalTourSignal("GuidanceNextClicked");}catch(Exception ex){Report(ex.Message);}}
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
    async Task SaveGame(){if(OriginalTourActive){Report("教程不保存真实比赛档案");return;}
      try{
        string? dir=customSaveDir.Value;
        if(settings.IsGameStateSaveDirectoryPromptSuppressed&&!string.IsNullOrWhiteSpace(dir)&&Directory.Exists(dir)){await SaveGameToDirectory(dir);return;}
        var result=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="选择对局状态保存目录"});
        if(!result.IsOk||result.Value is null)return;dir=result.Value.Path;
        if(string.IsNullOrWhiteSpace(dir)||!Directory.Exists(dir))throw new InvalidOperationException("请选择已有的本地目录");
        var chosen=dir;customSaveDir.Value=chosen;
        ShowNativePrompt(new NativePromptDialogs.Prompt{Title="保存对局状态",Content=Tx("以后不再询问保存目录？本次仍会保存到："+chosen),PrimaryText="记住目录",CloseText="每次询问",
          OnPrimary=()=>{settings.IsGameStateSaveDirectoryPromptSuppressed=true;PersistSettings();_ = SaveGameToDirectory(chosen);},
          OnClose=()=>{settings.IsGameStateSaveDirectoryPromptSuppressed=false;PersistSettings();_ = SaveGameToDirectory(chosen);}});
      }catch(Exception ex){Report("保存失败："+ex.Message);}
    }
    async Task SaveGameToDirectory(string directory){if(OriginalTourActive){Report("教程不保存真实比赛档案");return;}try{var target=await archive.SaveGameInfoAsync(directory);Report("已保存 "+target);}catch(Exception ex){Report("保存失败："+ex.Message);}}
    async Task ImportGame(){if(OriginalTourActive){Report("教程不导入真实比赛档案");return;}
      try{var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入原版对局状态 JSON",AllowMultiple=false});if(!result.IsOk||result.Value?.FirstOrDefault() is not {} file)return;
         await using var stream=await file.OpenReadAsync();using var buffer=new MemoryStream();byte[] chunk=new byte[81920];int count;while((count=await stream.ReadAsync(chunk))>0){if(buffer.Length+count>32*1024*1024)throw new InvalidDataException("Game archive exceeds 32 MiB.");buffer.Write(chunk,0,count);}if(buffer.Length>32*1024*1024)throw new InvalidDataException("存档超过32MB。");
         byte[] originalBytes=buffer.ToArray();using(var json=System.Text.Json.JsonDocument.Parse(originalBytes)){if(json.RootElement.ValueKind!=System.Text.Json.JsonValueKind.Object)throw new InvalidDataException("不是对局存档 JSON。");}
         Confirm("导入对局状态","将按原版导入器读取选定文件的原始字节，替换当前内存对局，不修改源文件。",()=>_ = ImportGameBytes(originalBytes));
      }catch(Exception ex){Report("导入失败："+ex.Message);}
    }
    async Task ImportGameBytes(byte[] originalBytes){if(OriginalTourActive){Report("教程不导入真实比赛档案");return;}
      try{var dir=AppConstants.AppTempPath;Directory.CreateDirectory(dir);var temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".json");await File.WriteAllBytesAsync(temp,originalBytes);try{await shared.ImportGameAsync(temp);}finally{File.Delete(temp);}Refresh();Report("已导入对局。");}catch(Exception ex){Report("导入失败："+ex.Message);}
    }
}

















