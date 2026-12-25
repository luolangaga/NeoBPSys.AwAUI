using AwAUI;
using AwAUI.Desktop;
using AwAUI.UI;
using AwAUI.Platform;
using System.Runtime.InteropServices;
using NeoBPSys.AwAUI;
if(args.Contains("--capture-test")||args.Contains("--self-test")){
    string root=Path.Combine(Path.GetTempPath(),"NeoBPSys.AwAUI-Capture-"+Guid.NewGuid().ToString("N"));
    // Only the explicitly named migration fixture may reuse a synthetic TEMP profile for restart testing.
    int fixturePage=Array.IndexOf(args,"--page");
    if(args.Contains("--capture-test")&&fixturePage>=0&&fixturePage+1<args.Length&&args[fixturePage+1]=="legacy-migration-proof"&&
       Environment.GetEnvironmentVariable("NEOBP_LEGACY_UI_PROFILE_ROOT") is {} fixture){
        string full=Path.GetFullPath(fixture),prefix=Path.Combine(Path.GetTempPath(),"NeoBPSys.AwAUI-LegacyProof-");
        if(full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&Path.GetDirectoryName(full.TrimEnd(Path.DirectorySeparatorChar))==Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)&&Directory.Exists(full)&&
           (File.GetAttributes(full)&FileAttributes.ReparsePoint)==0&&File.Exists(Path.Combine(full,"synthetic-fixture.marker")))root=full;
    }
    AppContext.SetData("NeoBPSys.CaptureProfileRoot",root);
}
if(args.Contains("--self-test")){MainView.RunTourSpotlightChecks();MainView.RunClassicStartupPolicyChecks();return MatchDataPagesFixture.Run();}
NeoApplication.CaptureTest=args.Contains("--capture-test"); if(!NeoApplication.CaptureTest)MainView.InitialPackageFile=args.FirstOrDefault(a=>a.EndsWith(".bpui",StringComparison.OrdinalIgnoreCase)); if(!NeoApplication.CaptureTest && MainView.InitialPackageFile is {} activation && neo_bpsys_wpf.Core.Services.PortableBpuiActivationRelay.TryForwardAsync(MainView.BpuiInstanceIdentity,activation).GetAwaiter().GetResult())return 0;
var page=Array.IndexOf(args,"--page");if(page>=0 && page+1<args.Length)MainView.InitialPage=args[page+1];
MainView.InitializeClassicStartup();
return AwAppBuilder.Create().Run<NeoApplication>(args);
public sealed partial class NeoApplication : Application {
    public static bool CaptureTest;
    [LibraryImport("user32.dll")] private static partial uint GetDpiForSystem();
    [StructLayout(LayoutKind.Sequential)]private struct RectNative {public int Left,Top,Right,Bottom;}
    [LibraryImport("user32.dll",EntryPoint="SystemParametersInfoW")][return:MarshalAs(UnmanagedType.Bool)]private static partial bool SystemParametersInfo(uint action,uint param,out RectNative result,uint flags);
    [LibraryImport("user32.dll")] private static partial nint SetProcessDpiAwarenessContext(nint value);
    [LibraryImport("user32.dll")] private static partial nint SetThreadDpiAwarenessContext(nint value);
    protected override Node CreateMainView()=>StartupMigrationGate.CreateView();
    protected override void ConfigureMainWindow(WindowOptions options){
        float maxWidth=float.PositiveInfinity,maxHeight=float.PositiveInfinity;
        if(OperatingSystem.IsWindows()){SetProcessDpiAwarenessContext(new nint(-4));SetThreadDpiAwarenessContext(new nint(-4));float scale=Math.Max(96,GetDpiForSystem())/96f;
            if(SystemParametersInfo(0x0030,0,out var work,0)){maxWidth=Math.Max(480,(work.Right-work.Left)/scale-32);maxHeight=Math.Max(360,(work.Bottom-work.Top)/scale-36);}}
        var size=MainView.GetStartupWindowSize(maxWidth,maxHeight);options.Title=MainView.ClassicStartupRequested?"经典后台管理 · Neo BP System":"后台管理 · Neo BP System";options.Size=new Size(size.Width,size.Height);options.MinWidth=size.MinWidth;options.MinHeight=size.MinHeight;
        options.Decorations=WindowDecorations.ExtendClientArea;options.State=WindowState.Normal;options.Resizable=true;options.ShowInTaskbar=true;options.ShowActivated=true;options.StartupLocation=WindowStartupLocation.CenterScreen;
        if(CaptureTest){options.ShowActivated=false;options.ShowInTaskbar=false;options.Position=new Point(-3200,-2200);options.StartupLocation=WindowStartupLocation.Manual;}
    }
}



