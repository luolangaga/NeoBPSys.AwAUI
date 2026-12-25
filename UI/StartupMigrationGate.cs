using AwAUI;
using AwAUI.Css;
using AwAUI.Platform;
using AwAUI.UI;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Services;
using NeoBPSys.AwAUI.Frontend;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;

/// <summary>First-start gate: the live MainView (and all settings/data services) are constructed only after the user's migration decision.</summary>
internal sealed class StartupMigrationGate : Component
{
    enum Screen { Ask, Working, Cancelling, Welcome, Failed, Enter }
    readonly LegacyUserDataMigrationService service;
    readonly string destination;
    readonly string? fixtureLog;
    readonly string migrationCategories;
    readonly State<Screen> screen=new(Screen.Ask);
    readonly State<bool> promptOpen=new(true),workCommitted=new(false),celebrationReady=new(false);
    long firstWorkingFrame;
    Element? fixtureDialogIdentity,fixtureOldLogo,fixtureNewLogo;string fixtureStage="";
    bool leaveRequested;
    readonly State<string> phase=new("正在准备迁移"),phaseKey=new("Scanning");
    readonly State<string> detail=new("等待开始");
    readonly State<double> progress=new(0);
    readonly State<int> viewportWidth=new(1010),viewportHeight=new(800);
    readonly State<bool> indeterminate=new(true);
    readonly State<string> summary=new("");
    readonly State<string> failure=new("");
    readonly State<string> reportPath=new("");
    CancellationTokenSource? cancellation;
    MainView? main;
    bool windowHooksInstalled;
    string DecisionPath=>Path.Combine(destination,"LegacyMigrationDecision.v1.txt");
    StartupMigrationGate(LegacyUserDataMigrationService service,string destination,IReadOnlyList<string> categories,string? fixtureLog=null){this.service=service;this.destination=destination;this.fixtureLog=fixtureLog;this.migrationCategories=string.Join("、",categories);service.TemplateDirectory=Path.Combine(MainView.ResourceRoot,"FrontedLayouts");service.ValidateFrontedPackage=folder=>{_=FrontedPackage.LoadDirectory(folder);};service.ValidateOcrProfile=file=>{_=NeoBPSys.AwAUI.Ocr.SmartBpRegionProfileCodec.ReadFile(file);};}
    public static Node CreateView(){
        // Existing capture/self-test paths remain completely isolated from genuine WPF data.
        if(NeoApplication.CaptureTest){
            if(MainView.InitialPage!="legacy-migration-proof"||Environment.GetEnvironmentVariable("NEOBP_LEGACY_UI_FIXTURE_ROOT") is not {} proof)return new MainView();
            var parent=Path.GetDirectoryName(AppConstants.AppDataPath)!;
            var fake=new LegacyUserDataMigrationService(Path.Combine(parent,"LegacyAppData"),Path.Combine(parent,"LegacyOutput"),AppConstants.AppDataPath,AppConstants.AppOutputPath);
            return CreateIfDetected(fake,AppConstants.AppDataPath,proof);
        }
        return CreateIfDetected(LegacyUserDataMigrationService.ForCurrentUser(),AppConstants.AppDataPath,null);
    }
    static Node CreateIfDetected(LegacyUserDataMigrationService service,string destination,string? proof){
        try{
            var marker=Path.Combine(destination,"LegacyMigrationDecision.v1.txt");
            if(File.Exists(marker)){WriteFixture(proof,"decision-skipped");return EnterWithoutPrompt();}
            var detected=service.Detect();
            if(detected.HasLegacyData&&!detected.Completed){WriteFixture(proof,"detected");return new StartupMigrationGate(service,destination,detected.Categories,proof);}
            WriteFixture(proof,detected.Completed?"already-complete":"no-legacy-data");
        }catch(Exception ex){WriteFixture(proof,"detection-error:"+ex.GetType().Name);}
        return EnterWithoutPrompt();
    }
    static Node EnterWithoutPrompt(){if(NeoApplication.CaptureTest&&MainView.InitialPage=="legacy-migration-proof")MainView.InitialPage="home";return new MainView();}
    static void WriteFixture(string? path,string value){
        if(path is null||!NeoApplication.CaptureTest)return;
        try{Directory.CreateDirectory(path);File.AppendAllText(Path.Combine(path,"ui-states.txt"),value+Environment.NewLine);}catch{}
    }
    void LogFixture(string value)=>WriteFixture(fixtureLog,value);
    void MarkDeclined(){
        try{
            Directory.CreateDirectory(destination);
            if((File.GetAttributes(destination)&FileAttributes.ReparsePoint)==0&&!File.Exists(DecisionPath)){
                var temporary=DecisionPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{File.WriteAllText(temporary,"declined-v1");File.Move(temporary,DecisionPath,false);}
                finally{if(File.Exists(temporary))File.Delete(temporary);}
            }
        }catch(Exception ex){LogFixture("decline-marker-error:"+ex.GetType().Name);}
        LogFixture("declined");
    }
    void EnterMain(){
        if(screen.Peek()==Screen.Enter)return;
        RemoveWindowHooks();
        // Re-read the new settings now, not before migration. Original classic/modern choice is authoritative.
        if(!NeoApplication.CaptureTest)MainView.InitializeClassicStartup();
        else if(MainView.InitialPage=="legacy-migration-proof")MainView.InitialPage="home";
        screen.Value=Screen.Enter;
        LogFixture("entered-main");
    }
    sealed class ProgressRelay(Action<Action> post,Action<LegacyUserDataMigrationProgress> receive):IProgress<LegacyUserDataMigrationProgress>{
        readonly object sync=new(); LegacyUserDataMigrationProgress? latest; bool scheduled;long last;string lastPhase="";
        public void Report(LegacyUserDataMigrationProgress value){
            bool send=false;lock(sync){
                latest=value;string next=value.Phase.ToString();long now=Environment.TickCount64;
                if(!scheduled&&(now-last>=45||next!=lastPhase)){scheduled=true;last=now;lastPhase=next;send=true;}
            }
            if(send)post(()=>{LegacyUserDataMigrationProgress value;lock(sync){value=latest!;scheduled=false;}receive(value);});
        }
    }
    void StartMigration(){
        if(screen.Peek() is Screen.Working or Screen.Cancelling||Root?.Host?.Dispatcher is not {} dispatcher)return;
        workCommitted.Value=false;celebrationReady.Value=false;Interlocked.Exchange(ref firstWorkingFrame,0);long startedTick=Environment.TickCount64;
        cancellation?.Dispose();var token=new CancellationTokenSource();cancellation=token;
        phase.Value="正在扫描旧版资料";phaseKey.Value="Scanning";detail.Value="正在建立安全迁移计划";progress.Value=0;indeterminate.Value=true;failure.Value="";reportPath.Value="";screen.Value=Screen.Working;LogFixture("migration-started");
        var reporter=new ProgressRelay(action=>dispatcher.Post(action),value=>{
            if(cancellation!=token||workCommitted.Peek()||screen.Peek() is not (Screen.Working or Screen.Cancelling))return;
            phaseKey.Value=value.Phase.ToString();phase.Value=PhaseLabel(phaseKey.Peek());
            var total=value.BytesTotal;var copied=value.BytesCompleted;
            var filesTotal=value.FilesTotal;var filesDone=value.FilesCompleted;
            indeterminate.Value=value.Phase is LegacyUserDataMigrationPhase.Scanning or LegacyUserDataMigrationPhase.Converting or LegacyUserDataMigrationPhase.RollingBack||(total<=0&&filesTotal<=0);
            progress.Value=total>0?Math.Clamp(copied/(double)total*100,0,100):filesTotal>0?Math.Clamp(filesDone/(double)filesTotal*100,0,100):0;
            detail.Value=value.Phase==LegacyUserDataMigrationPhase.Converting?"正在核验旧版配置与前台布局格式":filesTotal>0?$"{(value.Phase==LegacyUserDataMigrationPhase.Committing?"应用":"复制")}阶段 · {filesDone:N0} / {filesTotal:N0} 个文件 · {FormatBytes(copied)} / {FormatBytes(total)}":"正在检查真实数据结构";
        });
        _=Task.Run(async()=>{
            try{
                var result=await service.MigrateAsync(true,reporter,token.Token).ConfigureAwait(false);
                if(result.Status is LegacyUserDataMigrationStatus.Completed or LegacyUserDataMigrationStatus.AlreadyCompleted or LegacyUserDataMigrationStatus.NoData){
                    dispatcher.Post(()=>{
                        if(cancellation!=token)return;
                        workCommitted.Value=true;screen.Value=Screen.Working;phaseKey.Value="Completed";
                        phase.Value="资料已安全迁移";detail.Value=$"迁移已完成 · 已处理 {result.FilesCopied:N0} 个文件";
                        progress.Value=100;indeterminate.Value=false;LogFixture("work-committed");
                    });
                    long visible=Interlocked.Read(ref firstWorkingFrame);if(visible==0)visible=startedTick+100;
                    long remaining=2075-(Environment.TickCount64-visible);
                    if(remaining>0)await Task.Delay(TimeSpan.FromMilliseconds(remaining)).ConfigureAwait(false);
                }
                dispatcher.Post(()=>{
                    if(cancellation!=token)return;
                    string status=result.Status.ToString();
                    reportPath.Value=result.ReportPath??"";
                    if(result.Status is LegacyUserDataMigrationStatus.Completed or LegacyUserDataMigrationStatus.AlreadyCompleted or LegacyUserDataMigrationStatus.NoData){
                        progress.Value=100;indeterminate.Value=false;summary.Value=$"已处理 {result.FilesCopied:N0} 个文件。旧版资料原样保留。"+(result.Conflicts.Count>0?$" {result.Conflicts.Count:N0} 个冲突项已安全保留，请查看迁移报告。":"");
                        screen.Value=Screen.Welcome;LogFixture("migration-completed");
                        bool reduced=Root?.Host?.Window.GetFeature<IReducedMotionPreference>()?.PrefersReducedMotion==true||Root?.Host?.Pipeline.StyleEngine.Environment.Media.PrefersReducedMotion==true;
                        if(reduced){celebrationReady.Value=true;LogFixture("celebration-ready-reduced");}else _=Task.Run(async()=>{await Task.Delay(650);dispatcher.Post(()=>{if(cancellation==token&&screen.Peek()==Screen.Welcome){celebrationReady.Value=true;LogFixture("celebration-ready");}});});
                    }else if(result.Status==LegacyUserDataMigrationStatus.Cancelled){
                        failure.Value="迁移已取消。旧版资料和迁移前的数据已保留。";screen.Value=Screen.Failed;LogFixture("migration-cancelled");
                    }else{
                        failure.Value="迁移未完成。原始资料保留，可以安全重试。"+(string.IsNullOrWhiteSpace(result.Error)?"":" "+result.Error[..Math.Min(180,result.Error.Length)]);screen.Value=Screen.Failed;LogFixture("migration-failed:"+status);
                    }
                });
            }catch(OperationCanceledException){dispatcher.Post(()=>{if(cancellation==token){failure.Value="迁移已取消，旧版资料仍保留。";screen.Value=Screen.Failed;LogFixture("migration-cancelled");}});}
            catch(Exception ex){dispatcher.Post(()=>{if(cancellation==token){failure.Value="迁移未完成："+ex.GetType().Name+"。旧版资料不会被修改。";screen.Value=Screen.Failed;LogFixture("migration-error:"+ex.GetType().Name);}});}
        });
    }
    static string PhaseLabel(string value)=>value switch{
        "Scan" or "Scanning" or "Detect" or "Planning"=>"正在检查旧版资料",
        "Copy" or "Copying" or "Staging"=>"正在安全复制资料",
        "Converting"=>"正在转换和核验真实旧版格式",
        "Validate" or "Validating" or "Verify" or "Verifying"=>"正在验证资料完整性",
        "Commit" or "Committing" or "Apply" or "Applying"=>"正在应用迁移结果",
        "Rollback" or "RollingBack"=>"正在撤回未完成的迁移",
        "Complete" or "Completed"=>"迁移完成",
        _=>"正在处理迁移数据"
    };
    static string FormatBytes(long bytes)=>bytes>=1048576?$"{bytes/1048576d:F1} MiB":bytes>=1024?$"{bytes/1024d:F1} KiB":$"{Math.Max(0,bytes)} B";
    void CancelMigration(){if(screen.Peek()!=Screen.Working||workCommitted.Peek())return;screen.Value=Screen.Cancelling;phaseKey.Value="RollingBack";phase.Value="正在安全取消";indeterminate.Value=true;cancellation?.Cancel();}
    void HandleClosing(WindowClosingEventArgs e){if(e.Reason==WindowCloseReason.UserClosing&&screen.Peek() is Screen.Working or Screen.Cancelling){e.Cancel=true;CancelMigration();}}
    protected override void OnMount(){
        if(Root is {} root&&root.Host is {} host){root.LayoutCompleted+=ResizeGate;ResizeGate(root);F.FluentControls.UseFluentUI(host);if(!host.Pipeline.StyleEngine.StyleSheets.Any(x=>ReferenceEquals(x.Sheet,Sheet)))host.AddStyleSheet(Sheet);global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(Root,global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark);}
        if(HostWindow is {} window){window.ClosingRequested+=HandleClosing;window.NonClientHitTest=HitTest;windowHooksInstalled=true;}
    }
    void ResizeGate(UIRoot root){if(root.Host is not {} host)return;var size=host.Window.ClientSize;int w=(int)Math.Round(size.Width),h=(int)Math.Round(size.Height);if(w>0&&viewportWidth.Peek()!=w)viewportWidth.Value=w;if(h>0&&viewportHeight.Peek()!=h)viewportHeight.Value=h;var panel=FindElement(root.RootElement,e=>e.GetAttribute("data-legacy-wizard")=="true");if(panel is null)return;var active=FindElement(panel,e=>e.HasClass("legacy-stage-active"));if(active is null)return;var renderedBounds=panel.GetBoundingClientRect();if(renderedBounds.Width<=0||renderedBounds.Height<=0)return;string tag=active.GetAttribute("data-legacy-stage")??"";if(tag=="Working"&&screen.Peek()==Screen.Working)Interlocked.CompareExchange(ref firstWorkingFrame,Environment.TickCount64,0);if(fixtureLog is not null&&tag!=fixtureStage){fixtureStage=tag;fixtureDialogIdentity??=panel;var oldLogo=FindElement(panel,e=>e.GetAttribute("data-legacy-logo")=="old");var newLogo=FindElement(panel,e=>e.GetAttribute("data-legacy-logo")=="new");fixtureOldLogo??=oldLogo;fixtureNewLogo??=newLogo;var bounds=renderedBounds;LogFixture($"modal-stage:{tag}:same={ReferenceEquals(panel,fixtureDialogIdentity)}:t={Environment.TickCount64}:bounds={bounds.X:F1},{bounds.Y:F1},{bounds.Width:F1},{bounds.Height:F1}:logos={ReferenceEquals(oldLogo,fixtureOldLogo)&&ReferenceEquals(newLogo,fixtureNewLogo)}");
            var dispatcher=root.Host?.Dispatcher;
            _=Task.Run(async()=>{await Task.Delay(460);dispatcher?.Post(()=>{if(fixtureStage!=tag||!panel.IsAttached)return;var settled=panel.GetBoundingClientRect();LogFixture($"modal-settled:{tag}:same={ReferenceEquals(panel,fixtureDialogIdentity)}:t={Environment.TickCount64}:bounds={settled.X:F1},{settled.Y:F1},{settled.Width:F1},{settled.Height:F1}");});});}}
    static Element? FindElement(Element root,Func<Element,bool> predicate){var pending=new Stack<Element>();pending.Push(root);while(pending.Count>0){var e=pending.Pop();if(predicate(e))return e;foreach(var child in e.Children)pending.Push(child);}return null;}
    void RemoveWindowHooks(){if(Root is {} root)root.LayoutCompleted-=ResizeGate;if(windowHooksInstalled&&HostWindow is {} window){window.ClosingRequested-=HandleClosing;window.NonClientHitTest=null;windowHooksInstalled=false;}}
    protected override void OnUnmount(){RemoveWindowHooks();cancellation?.Cancel();cancellation?.Dispose();}
    WindowHitTestKind HitTest(Point p){if(HostWindow is not {} window||window.Host?.Window.ClientSize is not {} size)return WindowHitTestKind.Client;if(!window.IsMaximized){bool l=p.X<6,r=p.X>=size.Width-6,t=p.Y<6,b=p.Y>=size.Height-6;if(t)return l?WindowHitTestKind.ResizeNorthWest:r?WindowHitTestKind.ResizeNorthEast:WindowHitTestKind.ResizeNorth;if(b)return l?WindowHitTestKind.ResizeSouthWest:r?WindowHitTestKind.ResizeSouthEast:WindowHitTestKind.ResizeSouth;if(l)return WindowHitTestKind.ResizeWest;if(r)return WindowHitTestKind.ResizeEast;}return p.Y<35&&p.X<size.Width-108?WindowHitTestKind.Caption:WindowHitTestKind.Client;}
    sealed class GateWindowActions(StartupMigrationGate owner):F.IWindowActions{
        public bool IsMaximized=>owner.HostWindow?.IsMaximized??false;
        public bool IsActive=>owner.HostWindow?.Host?.Window.IsActive??true;
        public bool BeginDragMove()=>owner.HostWindow?.BeginDragMove()??false;
        public bool BeginDragResize(WindowResizeEdge edge)=>owner.HostWindow?.BeginDragResize(edge)??false;
        public bool ToggleMaximize()=>owner.HostWindow?.ToggleMaximize()??false;
        public bool Minimize()=>owner.HostWindow?.Minimize()??false;
        public void Close(){if(owner.screen.Peek() is Screen.Working or Screen.Cancelling)owner.CancelMigration();else owner.HostWindow?.Close();}
    }
    void RequestLeave(bool declined){if(leaveRequested)return;leaveRequested=true;if(declined)MarkDeclined();}
    void PrimaryAction(System.ComponentModel.CancelEventArgs e){
        switch(screen.Peek()){
            case Screen.Ask:case Screen.Failed:e.Cancel=true;StartMigration();break;
            case Screen.Welcome:if(!celebrationReady.Peek()){e.Cancel=true;break;}RequestLeave(false);break;
            default:e.Cancel=true;break;
        }
    }
    void CloseAction(System.ComponentModel.CancelEventArgs e){
        switch(screen.Peek()){
            case Screen.Ask:case Screen.Failed:RequestLeave(true);break;
            case Screen.Working:case Screen.Cancelling:e.Cancel=true;CancelMigration();break;
            case Screen.Welcome:if(!celebrationReady.Peek()){e.Cancel=true;break;}if(!string.IsNullOrWhiteSpace(reportPath.Peek())){e.Cancel=true;OpenReport();}else RequestLeave(false);break;
            default:e.Cancel=true;break;
        }
    }
    void NativeClosing(F.ContentDialogClosingEventArgs e){
        if(screen.Peek() is Screen.Working or Screen.Cancelling){e.Cancel=true;CancelMigration();return;}
        if(screen.Peek() is Screen.Ask or Screen.Failed)RequestLeave(true);
        else if(screen.Peek()==Screen.Welcome){if(!celebrationReady.Peek()){e.Cancel=true;return;}RequestLeave(false);}
    }
    F.ContentDialog Wizard(Screen current){
        bool working=current is Screen.Working or Screen.Cancelling,welcome=current==Screen.Welcome,failed=current==Screen.Failed;
        return new F.ContentDialog{
            Key="legacy-migration-single-dialog",Id="LegacyMigrationWizard",Attributes=new AttributeDictionary{{"data-legacy-wizard","true"}},
            IsOpen=promptOpen.Value,IsOpenChanged=v=>promptOpen.Value=v,Width=650,
            Title="Neo BP System · 资料迁移",Content=WizardContent(current),
            PrimaryButtonText=welcome?(celebrationReady.Value?"开始使用":"迁移完成"):failed?"安全重试":working?(workCommitted.Value?"迁移完成":"正在迁移"):"迁移资料",
            CloseButtonText=welcome?(!string.IsNullOrWhiteSpace(reportPath.Value)?"查看迁移报告":"关闭"):failed?"暂不迁移":working?(current==Screen.Cancelling?"正在取消":"取消迁移"):"跳过",
            DefaultButton=working||(welcome&&!celebrationReady.Value)?F.ContentDialogButton.None:F.ContentDialogButton.Primary,
            IsPrimaryButtonEnabled=!working&&(!welcome||celebrationReady.Value),IsEnabled=current!=Screen.Cancelling&&(!working||!workCommitted.Value)&&(!welcome||celebrationReady.Value),
            IsLightDismissEnabled=false,PrimaryButtonClick=PrimaryAction,CloseButtonClick=CloseAction,Closing=NativeClosing,
            Closed=_=>{if(leaveRequested)EnterMain();}
        };
    }
    static ImageSource? cachedOldBrand,cachedNewBrand;
    static ImageSource OldBrandIcon=>cachedOldBrand??=ImageSource.FromFile(MainView.OriginalBrandIconPath);
    static ImageSource BrandIcon=>cachedNewBrand??=ImageSource.FromFile(MainView.BrandIconPath);
    static Node Flight(string suffix)=>new Div{Key="file-"+suffix,Class="legacy-flight legacy-flight-"+suffix,Children=[new Div{Class="legacy-paper-fold"},new Div{Class="legacy-paper-line line-one"},new Div{Class="legacy-paper-line line-two"}]};
    static Node BrandVisual(Screen stage){
        string state=stage is Screen.Working or Screen.Cancelling?"working":stage==Screen.Welcome?"welcome":stage==Screen.Failed?"failed":"ask";
        return new Div{Key="legacy-persistent-brand-visual",Class="legacy-brand-visual legacy-visual-"+state,Children=[
            new Div{Key="legacy-old-logo",Class="legacy-logo legacy-logo-old",Attributes={{"data-legacy-logo","old"}},Children=[new Div{Class="legacy-logo-inner",Children=[new Image{Source=OldBrandIcon,Width=70,Height=70}]}]},
            new Div{Key="legacy-new-logo",Class="legacy-logo legacy-logo-new",Attributes={{"data-legacy-logo","new"}},Children=[
                new Image{Source=BrandIcon,Width=76,Height=76},new Div{Class="legacy-check-layer",Children=[new Div{Class="legacy-check-short"},new Div{Class="legacy-check-long"}]}]},
            new Div{Class="legacy-flight-guide"},Flight("a"),Flight("b"),Flight("c"),Flight("d")
        ]};
    }
    void OpenReport(){try{if(File.Exists(reportPath.Peek()))_=Platform.Launcher.LaunchUriAsync(new Uri(Path.GetFullPath(reportPath.Peek())));}catch{}}
    static Text Label(string text,string cls)=>new(text){Class=cls};
    static Node Stage(string name,bool active,params Node[] content)=>new Div{
        Key="legacy-stage-"+name,Class="legacy-stage legacy-"+name.ToLowerInvariant()+(active?" legacy-stage-active":""),
        Attributes={{"data-legacy-stage",name},{"aria-hidden",active?"false":"true"}},Children=[..content]
    };
    Node WizardContent(Screen current){
        bool working=current is Screen.Working or Screen.Cancelling,welcome=current==Screen.Welcome,failed=current==Screen.Failed;
        int height=Math.Clamp(viewportHeight.Value-196,256,346);
        return new Div{Class="legacy-stage-viewport",Style=$"height:{height}px;",Children=[
            BrandVisual(current),
            Stage("Ask",current==Screen.Ask,Label("SAFE MIGRATION","legacy-kicker"),
                Label("发现旧版 Neo BP System 资料","legacy-heading"),Label("是否将熟悉的配置、布局和比赛资料安全迁移到新版本？","legacy-description"),
                Label("发现："+migrationCategories,"legacy-detail"),Label("确认前不读取内容；旧资料不改动，新版资料不覆盖。","legacy-footnote")),
            Stage("Working",working,Label("SAFE MIGRATION","legacy-kicker"),Label("正在迁移您的资料","legacy-heading"),
                Label(phase.Value,"legacy-description"),new F.ProgressBar{Key="legacy-progress-"+phaseKey.Value,Id="LegacyMigrationProgress",Minimum=0,Maximum=100,Value=working?progress.Value:0,IsIndeterminate=working&&indeterminate.Value,Height=6,CornerRadius=3,Style="width:100%;"},
                Label(detail.Value,"legacy-detail"),Label("旧版资料始终安全留存","legacy-footnote")),
            Stage("Welcome",welcome,Label("MIGRATION COMPLETE","legacy-kicker"),
                Label("欢迎使用 Neo BP System","legacy-heading"),Label(summary.Value,"legacy-description")),
            Stage("Failed",failed,Label("SAFE MIGRATION","legacy-kicker"),Label("暂未完成迁移","legacy-heading"),Label(failure.Value,"legacy-description"),
                Label("可以安全重试，或暂不迁移。","legacy-footnote"))
        ]};
    }
    protected override Node Build(){
        var current=screen.Value;
        if(current==Screen.Enter)return main??=new MainView();
        return new Div{Class="legacy-root",Style=$"width:{viewportWidth.Value}px;height:{viewportHeight.Value}px;",Children=[
            new F.FluentTitleBar{Title="Neo BP System",IconSource=BrandIcon,Height=35,IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",CaptionButtonWidth=36,WindowActions=new GateWindowActions(this)},
            new Div{Class="legacy-body",Children=[new Image{Source=BrandIcon,Width=64,Height=64},Label("Neo BP System","legacy-backdrop-title")]},
            Wizard(current)
        ]};
    }
    static readonly StyleSheet Sheet=StyleSheet.Parse("""
.legacy-root{width:100%;height:100%;display:flex;flex-direction:column;box-sizing:border-box;overflow:hidden;background:#202020;color:#f5f5f5;}
.legacy-body{flex:1;min-height:0;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:16px;opacity:.22;}
.legacy-backdrop-title{font-size:28px;font-weight:600;letter-spacing:1px;}
.legacy-stage-viewport{position:relative;width:100%;min-width:0;overflow:hidden;box-sizing:border-box;}
.legacy-brand-visual{position:absolute;top:6px;left:0;right:0;height:148px;overflow:hidden;}
.legacy-logo{position:absolute;left:50%;top:75px;width:92px;height:92px;margin-left:-46px;margin-top:-46px;border-radius:24px;display:flex;align-items:center;justify-content:center;box-sizing:border-box;transition:opacity 260ms ease-out,transform 520ms cubic-bezier(.22,1,.36,1);}
.legacy-logo-old{background:#323232;border:1px solid #ffffff1c;opacity:1;transform:translateX(0) scale(1);}
.legacy-logo-inner{width:80px;height:80px;display:flex;align-items:center;justify-content:center;}
.legacy-logo-new{background:#223443;border:1px solid #76d7ff45;opacity:0;transform:translateX(150px) scale(.65);}
.legacy-visual-ask .legacy-logo-inner{animation:legacy-old-breathe 1550ms ease-in-out infinite;}
.legacy-visual-working .legacy-logo-old{transform:translateX(-122px) scale(.84);opacity:1;}
.legacy-visual-working .legacy-logo-new{transform:translateX(122px) scale(.84);opacity:1;}
.legacy-visual-welcome .legacy-logo-old{transform:translateX(-150px) scale(.70);opacity:0;}
.legacy-visual-welcome .legacy-logo-new{transform:translateX(0) scale(1.08);opacity:1;background:#1a3a34;border-color:#8ce6b755;}
.legacy-visual-failed .legacy-logo-old{transform:translateX(0) scale(1);opacity:1;}
.legacy-visual-failed .legacy-logo-new{transform:translateX(145px) scale(.65);opacity:0;}
.legacy-flight-guide{position:absolute;left:50%;top:75px;margin-left:-80px;width:160px;height:1px;background:#93d8f330;opacity:0;transition:opacity 260ms ease-out;}
.legacy-visual-working .legacy-flight-guide{opacity:1;}
.legacy-flight{position:absolute;left:50%;top:75px;margin-left:-10px;margin-top:-14px;width:20px;height:26px;border-radius:4px;background:#edf8ff;border:1px solid #a2d9f2;box-shadow:0 2px 8px #64c7f640;opacity:0;transform:translateX(-90px) scale(.8);pointer-events:none;}
.legacy-paper-fold{position:absolute;right:0;top:0;width:7px;height:7px;border-radius:0 3px 0 3px;background:#78d3fa;}
.legacy-paper-line{position:absolute;left:4px;height:2px;border-radius:1px;background:#7b9bad;}
.line-one{top:11px;width:10px;}.line-two{top:16px;width:8px;}
.legacy-visual-working .legacy-flight-a{animation:legacy-arc-high 1200ms cubic-bezier(.42,0,.58,1) 0ms infinite;}
.legacy-visual-working .legacy-flight-b{animation:legacy-arc-low 1200ms cubic-bezier(.42,0,.58,1) 200ms infinite;}
.legacy-visual-working .legacy-flight-c{animation:legacy-arc-high 1200ms cubic-bezier(.42,0,.58,1) 400ms infinite;}
.legacy-visual-working .legacy-flight-d{animation:legacy-arc-low 1200ms cubic-bezier(.42,0,.58,1) 620ms infinite;}
.legacy-check-layer{position:absolute;inset:6px;border-radius:19px;background:#0a1a15cc;opacity:0;transition:opacity 180ms ease-out;}
.legacy-visual-welcome .legacy-check-layer{opacity:1;transition-delay:100ms;}
.legacy-check-short,.legacy-check-long{position:absolute;height:5px;border-radius:3px;background:#a4f8c5;transform-origin:0 50%;}
.legacy-check-short{left:19px;top:41px;width:24px;transform:rotate(45deg) scaleX(0);}
.legacy-check-long{left:35px;top:58px;width:44px;transform:rotate(-49deg) scaleX(0);}
.legacy-visual-welcome .legacy-check-short{animation:legacy-draw-short 180ms cubic-bezier(.2,.85,.3,1) 140ms both;}
.legacy-visual-welcome .legacy-check-long{animation:legacy-draw-long 270ms cubic-bezier(.2,.85,.3,1) 310ms both;}
.legacy-stage{position:absolute;left:0;right:0;top:151px;bottom:0;box-sizing:border-box;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:9px;padding:4px 12px;opacity:0;transform:translateY(12px) scale(.975);pointer-events:none;transition:opacity 260ms ease-out,transform 420ms cubic-bezier(.16,1,.3,1);}
.legacy-stage.legacy-stage-active{opacity:1;transform:translateY(0) scale(1);pointer-events:auto;}
.legacy-ask.legacy-stage-active{animation:legacy-intro 400ms cubic-bezier(.16,1,.3,1) both;}
.legacy-welcome.legacy-stage-active{transition-delay:610ms;}
.legacy-kicker{font-size:11px;font-weight:600;letter-spacing:2px;color:#8ad4f6;}
.legacy-heading{font-size:26px;font-weight:600;text-align:center;}
.legacy-description{font-size:14px;line-height:1.4;color:#dfdfdf;text-align:center;}
.legacy-detail,.legacy-footnote{font-size:12px;color:#bdbdbd;text-align:center;}
@keyframes legacy-old-breathe{0%,100%{transform:rotate(-1.4deg) scale(.98)}50%{transform:rotate(1.4deg) scale(1.035)}}
@keyframes legacy-arc-high{0%{opacity:0;transform:translate(-89px,0) rotate(-14deg) scale(.76)}14%{opacity:1}34%{transform:translate(-38px,-29px) rotate(-8deg) scale(1)}63%{transform:translate(39px,-36px) rotate(9deg) scale(1)}85%{opacity:1;transform:translate(81px,-12px) rotate(6deg) scale(.86)}100%{opacity:0;transform:translate(106px,0) rotate(0) scale(.54)}}
@keyframes legacy-arc-low{0%{opacity:0;transform:translate(-89px,0) rotate(12deg) scale(.78)}14%{opacity:1}34%{transform:translate(-38px,25px) rotate(8deg) scale(1)}63%{transform:translate(39px,32px) rotate(-8deg) scale(1)}85%{opacity:1;transform:translate(81px,12px) rotate(-7deg) scale(.86)}100%{opacity:0;transform:translate(106px,0) rotate(0) scale(.54)}}
@keyframes legacy-draw-short{0%{transform:rotate(45deg) scaleX(0)}100%{transform:rotate(45deg) scaleX(1)}}
@keyframes legacy-draw-long{0%{transform:rotate(-49deg) scaleX(0)}100%{transform:rotate(-49deg) scaleX(1)}}
@keyframes legacy-intro{0%{opacity:0;transform:translateY(14px) scale(.97)}100%{opacity:1;transform:translateY(0) scale(1)}}
@media(max-height:600px){.legacy-brand-visual{height:110px;}.legacy-logo{top:55px;}.legacy-stage{top:112px;gap:5px;padding:5px 8px;}.legacy-heading{font-size:22px;}.legacy-footnote{font-size:11px;}}
@media(prefers-reduced-motion:reduce){.legacy-stage,.legacy-logo,.legacy-logo-inner,.legacy-flight,.legacy-check-layer,.legacy-check-short,.legacy-check-long,.legacy-flight-guide{animation:none!important;transition:none!important;}.legacy-visual-working .legacy-flight{opacity:0;}.legacy-welcome.legacy-stage-active{transition-delay:0ms;}.legacy-visual-welcome .legacy-check-short{transform:rotate(45deg) scaleX(1);}.legacy-visual-welcome .legacy-check-long{transform:rotate(-49deg) scaleX(1);}}
""");
}