using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using F=AwA.FluentUI;

namespace NeoBPSys.AwAUI;

public sealed partial class MainView
{
    // Resolved once before window creation. A change to the desired mode is applied
    // on the next launch, matching the original WPF ApplicationHostService.
    public static bool ClassicStartupRequested {get;private set;}
    static string? classicFixtureSettingsPath;
    static string StartupSettingsPath=>Path.Combine(AppConstants.AppDataPath,"Settings.json");
    static bool IsClassicStartupFile(string path)
    {
        if(!File.Exists(path)||new FileInfo(path).Length>4*1024*1024)return false;
        return GameJson.ReadSettings(File.ReadAllText(path)).IsClassicMode;
    }
    public static void InitializeClassicStartup()
    {
        ClassicStartupRequested=false;classicFixtureSettingsPath=null;
        try
        {
            if(NeoApplication.CaptureTest)
            {
                if(InitialPage!="classic-startup-proof"||
                   Environment.GetEnvironmentVariable("NEOBP_CLASSIC_FIXTURE_ROOT") is not {} root)return;
                string full=Path.GetFullPath(root);
                DirectoryInfo? repository=new DirectoryInfo(AppContext.BaseDirectory);
                while(repository is not null&&!File.Exists(Path.Combine(repository.FullName,"NeoBPSys.AwAUI.csproj")))repository=repository.Parent;
                if(repository is null)return;
                string artifacts=Path.Combine(repository.FullName,"artifacts")+Path.DirectorySeparatorChar;
                if(!full.StartsWith(artifacts,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(full)||(File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)return;
                // The fixture runner creates an explicit independent directory. No production settings access.
                classicFixtureSettingsPath=Path.Combine(full,"Settings.json");
                ClassicStartupRequested=IsClassicStartupFile(classicFixtureSettingsPath);
            }
            else ClassicStartupRequested=IsClassicStartupFile(StartupSettingsPath);
        }
        catch{ClassicStartupRequested=false;} // Existing LoadSettings reports malformed settings on normal launch.
    }
    public readonly record struct StartupWindowSize(float Width,float Height,float MinWidth,float MinHeight);
    public static StartupWindowSize GetStartupWindowSize(float maxWidth=float.PositiveInfinity,float maxHeight=float.PositiveInfinity)
        =>CalculateStartupWindowSize(ClassicStartupRequested,maxWidth,maxHeight);
    internal static StartupWindowSize CalculateStartupWindowSize(bool classic,float maxWidth,float maxHeight)
    {
        float width=classic?1280:1010,height=classic?760:800;
        if(float.IsFinite(maxWidth))width=Math.Min(width,Math.Max(1,maxWidth));
        if(float.IsFinite(maxHeight))height=Math.Min(height,Math.Max(1,maxHeight));
        return new(width,height,Math.Min(width,classic?1200:680),Math.Min(height,classic?760:460));
    }
    Node ClassicModeStartupSettingsControl()=>new F.ToggleSwitch{
        Id="ClassicStartupToggle",IsOn=settings.IsClassicMode,
        OnContent=AppLocale.Text("经典模式"),OffContent=AppLocale.Text("现代模式"),
        IsOnChanged=SetClassicStartupMode
    };
    void SetClassicStartupMode(bool classic)
    {
        if(settings.IsClassicMode==classic)return;
        bool previous=settings.IsClassicMode;
        try
        {
            settings.IsClassicMode=classic;
            if(NeoApplication.CaptureTest)
            {
                if(classicFixtureSettingsPath is null)throw new InvalidOperationException("Only the inactive synthetic classic-startup fixture can persist.");
                Directory.CreateDirectory(Path.GetDirectoryName(classicFixtureSettingsPath)!);
                WriteOwnSettingsAtomic(classicFixtureSettingsPath,GameJson.WriteSettings(settings));
                if(!File.Exists(classicFixtureSettingsPath)||IsClassicStartupFile(classicFixtureSettingsPath)!=classic)throw new IOException("Fixture mode was not persisted.");
            }
            else
            {
                PersistSettings();
                if(!File.Exists(StartupSettingsPath)||IsClassicStartupFile(StartupSettingsPath)!=classic)throw new IOException("Startup mode was not persisted.");
            }
            Report(classic==ClassicStartupRequested
                ?AppLocale.Text("已恢复当前启动模式")
                :AppLocale.Text("已保存启动模式，下次启动软件后生效。当前比赛不会中断。"));
        }
        catch(Exception ex)
        {
            settings.IsClassicMode=previous;
            Report(AppLocale.Text("保存启动模式失败：")+ex.Message);
        }
        Refresh();
    }
    Node BuildClassicPrimaryShell()=>TourTarget(
        new Div{Style="flex:1;min-width:0;min-height:0;overflow:hidden;",Children=[ClassicBackendCard(true)]},
        "ClassicPrimaryShell");
    void ClassicSwitchToModern(bool isPrimary)
    {
        if(isPrimary)
        {
            SetClassicStartupMode(false);
            if(!settings.IsClassicMode)Report(AppLocale.Text("下次启动将使用现代后台；当前比赛继续运行。"));
        }
        else{CloseClassicWindows();Go("home");}
    }
    bool primaryExitConfirmed;
    bool primaryProgrammaticCloseObserved;
    int primaryUserCloseRequests;
    // OS user-close and the custom caption share the same confirmation.
    // Programmatic/owner/shutdown paths never recursively prompt.
    void OnPrimaryClosingRequested(WindowClosingEventArgs e)
    {
        if(e.Reason!=WindowCloseReason.UserClosing)
        {
            if(e.Reason==WindowCloseReason.Programmatic&&primaryExitConfirmed)primaryProgrammaticCloseObserved=true;
            return;
        }
        e.Cancel=true;primaryUserCloseRequests++;
        RequestPrimaryExit();
    }
    readonly State<bool> primaryExitDialogOpen=new(false);
    void RequestPrimaryExit()
    {
        if(modalOpen.Peek()||primaryExitDialogOpen.Peek()||primaryExitConfirmed)return;
        CancelPostGameRecognition();
        // Always target the primary shell; never reuse a secondary classic modal owner.
        primaryExitDialogOpen.Value=true;
    }
    Node PrimaryExitDialog()=>new AwA.FluentUI.ContentDialog
    {
        Id="NativePrimaryExitDialog",
        IsOpen=primaryExitDialogOpen.Value,
        IsOpenChanged=open=>primaryExitDialogOpen.Value=open,
        Title=AppLocale.Key("Warning","警告"),
        Content=Tx(AppLocale.Key("AreYouSureYouWantToExit","是否确认退出？")),
        PrimaryButtonText=AppLocale.Key("Confirm","确认"),
        CloseButtonText=AppLocale.Key("Cancel","取消"),
        DefaultButton=AwA.FluentUI.ContentDialogButton.Primary,
        IsLightDismissEnabled=false,
        Closed=result=>{
            if(result!=AwA.FluentUI.ContentDialogResult.Primary){Root?.Host?.Dispatcher?.Post(ProcessPendingBpuiActivation);return;}
            if(primaryExitConfirmed)return;
            primaryExitConfirmed=true;
            Root?.Host?.Dispatcher?.Post(()=>HostWindow?.Close());
        }
    };
    [LibraryImport("user32.dll",EntryPoint="EnumWindows")]
    private static unsafe partial int ClassicEnumWindows(delegate* unmanaged[Stdcall]<nint,nint,int> callback,nint state);
    [LibraryImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]
    private static partial uint ClassicGetWindowThreadProcessId(nint hwnd,out uint processId);
    [LibraryImport("user32.dll",EntryPoint="GetWindowTextW")]
    private static unsafe partial int ClassicGetWindowText(nint hwnd,char* buffer,int length);
    [LibraryImport("user32.dll",EntryPoint="GetWindow")]
    private static partial nint ClassicGetWindow(nint hwnd,uint command);
    [LibraryImport("user32.dll",EntryPoint="PostMessageW")]
    private static partial int ClassicPostMessage(nint hwnd,uint message,nint wParam,nint lParam);
    [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvStdcall)})]
    private static unsafe int FindOwnProofPrimary(nint hwnd,nint state)
    {
        ClassicGetWindowThreadProcessId(hwnd,out uint pid);
        if(pid!=(uint)Environment.ProcessId||ClassicGetWindow(hwnd,4)!=0)return 1;
        char* title=stackalloc char[160];int chars=ClassicGetWindowText(hwnd,title,160);
        if(chars<=0||new ReadOnlySpan<char>(title,chars).IndexOf("Neo BP System",StringComparison.Ordinal)<0)return 1;
        *(nint*)state=hwnd;return 0;
    }
    static unsafe void PostOwnPrimaryUserCloseProof()
    {
        if(!OperatingSystem.IsWindows()||!NeoApplication.CaptureTest||InitialPage!="classic-startup-proof")
            throw new InvalidOperationException("Native close messages are restricted to the independent proof process.");
        nint hwnd=0;_=ClassicEnumWindows(&FindOwnProofPrimary,(nint)(&hwnd));
        if(hwnd==0||ClassicPostMessage(hwnd,0x0010,0,0)==0)throw new InvalidOperationException("Own primary HWND close message failed.");
    }
    internal static void RunClassicStartupPolicyChecks()
    {
        void Assert(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        var c=CalculateStartupWindowSize(true,float.PositiveInfinity,float.PositiveInfinity);
        Assert(c==new StartupWindowSize(1280,760,1200,760),"original classic startup dimensions");
        var m=CalculateStartupWindowSize(false,1440,900);
        Assert(m==new StartupWindowSize(1010,800,680,460),"original modern startup dimensions");
        c=CalculateStartupWindowSize(true,1050,620);
        Assert(c==new StartupWindowSize(1050,620,1050,620),"classic adjusted to work area");
        Assert(GameJson.ReadSettings(GameJson.WriteSettings(new neo_bpsys_wpf.Core.Models.Settings{IsClassicMode=true})).IsClassicMode,"classic setting source-generated roundtrip");
        Assert(!GameJson.ReadSettings(GameJson.WriteSettings(new neo_bpsys_wpf.Core.Models.Settings{IsClassicMode=false})).IsClassicMode,"modern setting source-generated roundtrip");
        Console.WriteLine("Classic startup policy: 5/5 checks passed.");
    }
    bool classicStartupProofStarted;
    void BeginClassicStartupProof()
    {
        if(classicStartupProofStarted||!NeoApplication.CaptureTest||InitialPage!="classic-startup-proof"||classicFixtureSettingsPath is null||
           Root?.Host?.Dispatcher is not {} scheduler)return;
        classicStartupProofStarted=true;
        string root=Path.GetDirectoryName(classicFixtureSettingsPath)!;
        Directory.CreateDirectory(root);
        string tag=ClassicStartupRequested?"Classic":"Modern";
        string log=Path.Combine(root,tag+"-proof.txt");
        _=Task.Run(async()=>{
            async Task Do(Action action)
            {
                var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                scheduler.Post(()=>{try{action();done.SetResult();}catch(Exception ex){done.SetException(ex);}});
                await done.Task.WaitAsync(TimeSpan.FromSeconds(8));
            }
            void Check(bool result,string label)
            {
                if(!result)throw new InvalidOperationException(label);
                File.AppendAllText(log,"PASS "+label+Environment.NewLine);
            }
            void Click(string id)
            {
                var ui=Root!;var target=FindTourElement(ui.RootElement,e=>id=="PrimaryExitConfirm"?e.HasClass("af-dialog-command")&&e.GetAttribute("aria-label")==AppLocale.Key("Confirm","确认"):id=="PrimaryExitCancel"?e.HasClass("af-dialog-command")&&e.GetAttribute("aria-label")==AppLocale.Key("Cancel","取消"):e.Id==id)??throw new InvalidOperationException("Native target missing: "+id);
                var bounds=target.GetBoundingClientRect();var center=new Point(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2);
                bool match=false;
                foreach(float x in new[]{.5f,.2f,.8f})
                {
                    var point=new Point(bounds.X+bounds.Width*x,bounds.Y+bounds.Height/2);
                    for(var hit=ui.Input.HitTester?.HitTest(point);hit is not null;hit=hit.Parent)
                        if(ReferenceEquals(hit,target)){match=true;center=point;break;}
                    if(match)break;
                }
                Check(match,"native target hit "+id);
                ui.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,center,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));
                ui.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,center,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));
                ui.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,center,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));
            }
            try
            {
                await Task.Delay(900);
                await Do(()=>{
                    settings.IsClassicMode=IsClassicStartupFile(classicFixtureSettingsPath);
                    Check(settings.IsClassicMode==ClassicStartupRequested,"fresh process reads isolated persisted startup mode");
                    var actual=Root!.Host!.Window.ClientSize;
                    Check(actual.Width>0&&actual.Height>0,"native client viewport is usable");
                    var classic=FindTourElement(Root.RootElement,e=>e.Id=="ClassicPrimaryShell");
                    Check((classic is not null)==ClassicStartupRequested,"actual primary shell matches persisted mode");
                    Check(classicWindows.Count==0,"no secondary preview window is created at startup");
                    SaveTourProofImage(Root,Path.Combine(root,tag+"-startup.png"));
                    if(!ClassicStartupRequested)Go("settings");
                });
                await Task.Delay(550);
                if(ClassicStartupRequested)
                {
                    await Do(()=>Click("ClassicSettingsPage"));await Task.Delay(500);
                    await Do(()=>{
                        Check(classicWindows.Count==1&&classicWindows[0].Host is not null,"classic settings opens a real secondary native window");
                        classicWindows[0].Close();
                    });
                    await Task.Delay(350);
                    await Do(()=>Check(classicWindows.Count==0&&FindTourElement(Root!.RootElement,e=>e.Id=="ClassicPrimaryShell") is not null,"closing secondary settings leaves classic primary alive"));
                }
                if(!ClassicStartupRequested)
                {
                    await Do(()=>{
                        var target=FindTourElement(Root!.RootElement,e=>e.Id=="ClassicStartupToggle")??throw new InvalidOperationException("Modern settings mode toggle missing");
                        var rect=target.GetBoundingClientRect();var clip=target.GetClippingRect();
                        File.AppendAllText(log,$"INFO settings toggle rect={rect}, clip={clip}"+Environment.NewLine);
                        if((rect.Y<clip.Y||rect.Y+rect.Height>clip.Y+clip.Height)&&target.GetScrollContainer() is {} scroll)
                            scroll.JumpTo(scroll.OffsetX,Math.Clamp(scroll.OffsetY+rect.Y-clip.Y-20,0,scroll.MaxOffset.Y));
                    });
                    await Task.Delay(450);
                    await Do(()=>SaveTourProofImage(Root!,Path.Combine(root,"Modern-settings-before-toggle.png")));
                }
                var oldMatch=game;
                await Do(()=>{
                    if(ClassicStartupRequested)Click("ClassicSwitchModern");
                    else Click("ClassicStartupToggle");
                });
                await Task.Delay(450);
                await Do(()=>{
                    Check(IsClassicStartupFile(classicFixtureSettingsPath)!=ClassicStartupRequested,"native control persists opposite startup mode");
                    Check((FindTourElement(Root!.RootElement,e=>e.Id=="ClassicPrimaryShell") is not null)==ClassicStartupRequested,"current primary shell remains unchanged until restart");
                    Check(ReferenceEquals(oldMatch,game),"switching desired mode leaves current match object intact");
                    SaveTourProofImage(Root!,Path.Combine(root,tag+"-switch-requested.png"));
                });
                await Do(PostOwnPrimaryUserCloseProof);await Task.Delay(450);
                await Do(()=>{
                    Check(primaryUserCloseRequests==1&&primaryExitDialogOpen.Peek()&&FindTourElement(Root!.RootElement,e=>e.HasClass("af-dialog-command")&&e.GetAttribute("aria-label")==AppLocale.Key("Confirm","确认")) is not null,"actual own HWND WM_CLOSE raises UserClosing and shows exit confirmation instead of closing");
                    ConfirmBpuiActivation("synthetic-exit-queue.bpui");
                    ProcessPendingBpuiActivation();
                    Check(pendingBpuiActivations.Count==1&&!modalOpen.Peek(),"package activation deferred behind the native exit dialog");
                    pendingBpuiActivations.Clear();
                    SaveTourProofImage(Root!,Path.Combine(root,tag+"-exit-confirmation.png"));
                    Click("PrimaryExitCancel");
                });
                await Task.Delay(400);
                await Do(()=>Check(!primaryExitDialogOpen.Peek()&&HostWindow?.Host is not null,"actual Cancel leaves the primary window running"));
                await Do(PostOwnPrimaryUserCloseProof);await Task.Delay(450);
                await Do(()=>{
                    Check(primaryUserCloseRequests==2&&primaryExitDialogOpen.Peek(),"second native close request again asks confirmation");
                    HostWindow!.Closed+=_=>{
                        if(primaryExitConfirmed&&primaryProgrammaticCloseObserved)
                        {
                            File.AppendAllText(log,"PASS actual confirmation produces Programmatic close with no confirmation loop"+Environment.NewLine);
                            File.WriteAllText(Path.Combine(root,tag+"-FINISHED"),"success");
                        }
                        else File.WriteAllText(Path.Combine(root,tag+"-ERROR.txt"),"Native confirmed close did not reach Programmatic lifecycle.");
                    };
                    Click("PrimaryExitConfirm");
                });
            }
            catch(Exception e){File.WriteAllText(Path.Combine(root,tag+"-ERROR.txt"),e.ToString());}
            finally{if(!primaryExitConfirmed)await Do(()=>HostWindow?.Close());}
        });
    }
}
