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
    readonly State<bool> promptOpen=new(true);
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
    void Skip(){
        try{
            Directory.CreateDirectory(destination);
            if((File.GetAttributes(destination)&FileAttributes.ReparsePoint)==0&&!File.Exists(DecisionPath)){
                var temporary=DecisionPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{File.WriteAllText(temporary,"declined-v1");File.Move(temporary,DecisionPath,false);}
                finally{if(File.Exists(temporary))File.Delete(temporary);}
            }
        }catch(Exception ex){LogFixture("decline-marker-error:"+ex.GetType().Name);}
        LogFixture("declined");EnterMain();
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
        cancellation?.Dispose();var token=new CancellationTokenSource();cancellation=token;
        phase.Value="正在扫描旧版资料";phaseKey.Value="Scanning";detail.Value="正在建立安全迁移计划";progress.Value=0;indeterminate.Value=true;failure.Value="";reportPath.Value="";screen.Value=Screen.Working;LogFixture("migration-started");
        var reporter=new ProgressRelay(action=>dispatcher.Post(action),value=>{
            if(cancellation!=token||screen.Peek() is not (Screen.Working or Screen.Cancelling))return;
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
                dispatcher.Post(()=>{
                    if(cancellation!=token)return;
                    string status=result.Status.ToString();
                    reportPath.Value=result.ReportPath??"";
                    if(result.Status is LegacyUserDataMigrationStatus.Completed or LegacyUserDataMigrationStatus.AlreadyCompleted or LegacyUserDataMigrationStatus.NoData){
                        progress.Value=100;indeterminate.Value=false;summary.Value=$"已处理 {result.FilesCopied:N0} 个文件。旧版资料原样保留。"+(result.Conflicts.Count>0?$" {result.Conflicts.Count:N0} 个冲突项已安全保留，请查看迁移报告。":"");
                        screen.Value=Screen.Welcome;LogFixture("migration-completed");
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
    void CancelMigration(){if(screen.Peek()!=Screen.Working)return;screen.Value=Screen.Cancelling;phaseKey.Value="RollingBack";phase.Value="正在安全取消";indeterminate.Value=true;cancellation?.Cancel();}
    void HandleClosing(WindowClosingEventArgs e){if(e.Reason==WindowCloseReason.UserClosing&&screen.Peek() is Screen.Working or Screen.Cancelling){e.Cancel=true;CancelMigration();}}
    protected override void OnMount(){
        if(Root is {} root&&root.Host is {} host){root.LayoutCompleted+=ResizeGate;ResizeGate(root);F.FluentControls.UseFluentUI(host);if(!host.Pipeline.StyleEngine.StyleSheets.Any(x=>ReferenceEquals(x.Sheet,Sheet)))host.AddStyleSheet(Sheet);global::AwAUI.Themes.Fluent.FluentTheme.SetVariant(Root,global::AwAUI.Themes.Fluent.FluentThemeVariant.Dark);}
        if(HostWindow is {} window){window.ClosingRequested+=HandleClosing;window.NonClientHitTest=HitTest;windowHooksInstalled=true;}
    }
    void ResizeGate(UIRoot root){if(root.Host is not {} host)return;var size=host.Window.ClientSize;int w=(int)Math.Round(size.Width),h=(int)Math.Round(size.Height);if(w>0&&viewportWidth.Peek()!=w)viewportWidth.Value=w;if(h>0&&viewportHeight.Peek()!=h)viewportHeight.Value=h;}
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
    F.ContentDialog Prompt()=>new(){
        Id="LegacyMigrationPrompt",IsOpen=promptOpen.Value,IsOpenChanged=v=>promptOpen.Value=v,
        Title="发现旧版 Neo BP System 资料",
        Content=new Div{Style="display:flex;flex-direction:column;gap:12px;",Children=[
            new Text("检测到旧版程序保存的配置、前台布局或比赛资料。是否安全迁移到新版本？"),
            new Text("发现的资料："+migrationCategories){Style="font-size:13px;"},
            new Text("只有确认后才读取并迁移资料。旧目录保持原样；新版已有资料不会被覆盖。"){Style="opacity:.75;font-size:13px;"}
        ]},
        PrimaryButtonText="迁移资料",CloseButtonText="跳过",DefaultButton=F.ContentDialogButton.Primary,IsLightDismissEnabled=false,
        Closed=result=>{if(result==F.ContentDialogResult.Primary)StartMigration();else Skip();}
    };
    static Node Icon(string glyph,string cls)=>new Div{Class=cls,Children=[new F.FontIcon{Glyph=glyph,Size=42}]};
    void OpenReport(){try{if(File.Exists(reportPath.Peek()))_=Platform.Launcher.LaunchUriAsync(new Uri(Path.GetFullPath(reportPath.Peek())));}catch{}}
    static Text Label(string text,string cls)=>new(text){Class=cls};
    protected override Node Build(){
        var current=screen.Value;
        if(current==Screen.Enter)return main??=new MainView();
        bool working=current is Screen.Working or Screen.Cancelling;bool welcome=current==Screen.Welcome;bool failed=current==Screen.Failed;
        string heading=welcome?"欢迎使用 Neo BP System":failed?"暂未完成迁移":working?"正在迁移您的资料":"为新的比赛体验做好准备";
        string body=welcome?summary.Value:failed?failure.Value:working?phase.Value:"熟悉的比赛资料，将在新的原生体验中继续陪伴您。";
        Node graphic=welcome?new Div{Class="legacy-orbit legacy-success",Children=[Icon("\uE73E","legacy-final-icon")]}:
            new Div{Class="legacy-orbit"+(working?" legacy-running":""),Children=[Icon("\uE8B7","legacy-old-icon"),new Div{Class="legacy-path",Children=[new Div{Class="legacy-dot"}]},new Div{Class="legacy-new-icon",Children=[new Image{Source=ImageSource.FromFile(Path.Combine(MainView.AssetRoot,"icon.png")),Width=48,Height=48}]}]};
        var contents=new List<Node>{Label(welcome?"MIGRATION COMPLETE":working?"SAFE MIGRATION":"NEO BP SYSTEM","legacy-kicker"),graphic,Label(heading,"legacy-heading"),Label(body,"legacy-description")};
        if(working){
            contents.Add(new F.ProgressBar{Key="legacy-progress-"+phaseKey.Value,Id="LegacyMigrationProgress",Minimum=0,Maximum=100,Value=progress.Value,IsIndeterminate=indeterminate.Value,Height=6,CornerRadius=3,Style="width:100%;"});
            contents.Add(Label(detail.Value,"legacy-detail"));
            contents.Add(new F.Button(current==Screen.Cancelling?"正在取消":"取消迁移",_=>CancelMigration()){IsEnabled=current==Screen.Working,Id="LegacyMigrationCancel"});
        }else if(welcome){contents.Add(new F.Button("开始使用",_=>EnterMain()){IsAccent=true,Id="LegacyMigrationContinue",Style="min-width:160px;height:38px;"});if(!string.IsNullOrWhiteSpace(reportPath.Value))contents.Add(new F.Button("查看迁移报告",_=>OpenReport()){IsSubtle=true,Id="LegacyMigrationReport"});}
        else if(failed){contents.Add(new Div{Style="display:flex;justify-content:center;gap:12px;",Children=[new F.Button("安全重试",_=>StartMigration()){IsAccent=true,Id="LegacyMigrationRetry"},new F.Button("暂不迁移",_=>Skip()){Id="LegacyMigrationSkip"}]});if(!string.IsNullOrWhiteSpace(reportPath.Value))contents.Add(new F.Button("查看迁移报告",_=>OpenReport()){IsSubtle=true,Id="LegacyMigrationReport"});}
        return new Div{Class="legacy-root",Style=$"width:{viewportWidth.Value}px;height:{viewportHeight.Value}px;",Children=[
            new F.FluentTitleBar{Title="Neo BP System",Height=35,IsPaneToggleVisible=false,ShowCaptionButtons=true,Background="transparent",CaptionButtonWidth=36,WindowActions=new GateWindowActions(this)},
            new Div{Class="legacy-body",Children=[new Div{Class="legacy-card"+(welcome?" legacy-welcome":""),Children=[..contents]},Label(current==Screen.Ask?"旧版数据始终保留 · 确认前不会读取比赛内容":"旧版资料安全留存 · 新版独立存储","legacy-footnote")]},
            Prompt()
        ]};
    }
    static readonly StyleSheet Sheet=StyleSheet.Parse("""
.legacy-root{width:100%;height:100%;display:flex;flex-direction:column;box-sizing:border-box;overflow:hidden;background:#202020;color:#f5f5f5;}
.legacy-body{flex:1;min-height:0;min-width:0;width:100%;box-sizing:border-box;overflow:auto;display:flex;flex-direction:column;align-items:center;justify-content:center;padding:28px;gap:20px;}
.legacy-card{width:100%;max-width:620px;box-sizing:border-box;flex-shrink:0;display:flex;flex-direction:column;align-items:center;gap:18px;padding:38px 32px;background:#292929;border:1px solid #ffffff15;border-radius:20px;box-shadow:0 12px 38px #0003;}
.legacy-kicker{font-size:11px;font-weight:600;letter-spacing:2px;color:#8ad4f6;}
.legacy-heading{font-size:30px;font-weight:600;text-align:center;}
.legacy-description{font-size:15px;line-height:1.45;color:#d4d4d4;text-align:center;}
.legacy-detail,.legacy-footnote{font-size:12px;color:#b1b1b1;text-align:center;}
.legacy-orbit{width:320px;height:132px;display:flex;align-items:center;justify-content:center;gap:12px;}
.legacy-old-icon,.legacy-new-icon,.legacy-final-icon{width:84px;height:84px;display:flex;align-items:center;justify-content:center;border-radius:24px;background:#393939;border:1px solid #ffffff1a;color:#c2c2c2;}
.legacy-new-icon{background:#244860;color:#a1e2ff;border-color:#64c8ef55;}
.legacy-final-icon{width:100px;height:100px;border-radius:50%;background:#1c634d;color:#9ef3b9;border:1px solid #7be6aa70;animation:legacy-arrive 420ms cubic-bezier(.16,1,.3,1) both;}
.legacy-path{position:relative;width:96px;height:2px;background:#ffffff24;border-radius:2px;}
.legacy-dot{position:absolute;left:0;top:-3px;height:8px;width:8px;border-radius:50%;background:#78d9ff;opacity:0;transform:translateX(0);}
.legacy-running .legacy-dot{animation:legacy-transfer 1100ms cubic-bezier(.42,0,.58,1) infinite;}
.legacy-welcome{animation:legacy-arrive 380ms cubic-bezier(.16,1,.3,1) both;}
@keyframes legacy-transfer{0%{transform:translateX(0);opacity:0}20%{opacity:1}80%{opacity:1}100%{transform:translateX(88px);opacity:0}}
@keyframes legacy-arrive{0%{opacity:0;transform:scale(.96) translateY(8px)}100%{opacity:1;transform:scale(1) translateY(0)}}
@media(max-height:560px){.legacy-card{padding:18px 22px;gap:10px;}.legacy-orbit{height:96px;}.legacy-heading{font-size:24px;}.legacy-body{padding:12px;gap:8px;}.legacy-footnote{display:none;}}
@media(prefers-reduced-motion:reduce){.legacy-running .legacy-dot,.legacy-final-icon,.legacy-welcome{animation:none!important;transition:none!important;}.legacy-running .legacy-dot{opacity:1;transform:translateX(44px);}}
""");
}