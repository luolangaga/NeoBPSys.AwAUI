using AwAUI;
using AwAUI.Desktop;
using AwAUI.UI;
using AwAUI.Platform;
using System.Runtime.InteropServices;
using NeoBPSys.AwAUI;
if(args.Contains("--self-test")){MainView.RunTourSpotlightChecks();return MatchDataPagesFixture.Run();}
NeoApplication.CaptureTest=args.Contains("--capture-test"); if(!NeoApplication.CaptureTest)MainView.InitialPackageFile=args.FirstOrDefault(a=>a.EndsWith(".bpui",StringComparison.OrdinalIgnoreCase)); if(!NeoApplication.CaptureTest && MainView.InitialPackageFile is {} activation && neo_bpsys_wpf.Core.Services.PortableBpuiActivationRelay.TryForwardAsync(MainView.BpuiInstanceIdentity,activation).GetAwaiter().GetResult())return 0;
var page=Array.IndexOf(args,"--page");if(page>=0 && page+1<args.Length)MainView.InitialPage=args[page+1];
return AwAppBuilder.Create().Run<NeoApplication>(args);
public sealed partial class NeoApplication : Application {
    public static bool CaptureTest;
    [LibraryImport("user32.dll")] private static partial uint GetDpiForSystem();
    [StructLayout(LayoutKind.Sequential)]private struct RectNative {public int Left,Top,Right,Bottom;}
    [LibraryImport("user32.dll",EntryPoint="SystemParametersInfoW")][return:MarshalAs(UnmanagedType.Bool)]private static partial bool SystemParametersInfo(uint action,uint param,out RectNative result,uint flags);
    [LibraryImport("user32.dll")] private static partial nint SetProcessDpiAwarenessContext(nint value);
    [LibraryImport("user32.dll")] private static partial nint SetThreadDpiAwarenessContext(nint value);
    protected override Node CreateMainView()=>new MainView();
    protected override void ConfigureMainWindow(WindowOptions options){
        float width=1010,height=800;
        if(OperatingSystem.IsWindows()){SetProcessDpiAwarenessContext(new nint(-4));SetThreadDpiAwarenessContext(new nint(-4));float scale=Math.Max(96,GetDpiForSystem())/96f;
            if(SystemParametersInfo(0x0030,0,out var work,0)){width=Math.Min(width,Math.Max(480,(work.Right-work.Left)/scale-32));height=Math.Min(height,Math.Max(360,(work.Bottom-work.Top)/scale-36));}}
        options.Title="后台管理 — Neo BP System";options.Size=new Size(width,height);options.MinWidth=Math.Min(width,680);options.MinHeight=Math.Min(height,460);
        options.Decorations=WindowDecorations.ExtendClientArea;options.State=WindowState.Normal;options.Resizable=true;options.ShowInTaskbar=true;options.ShowActivated=true;options.StartupLocation=WindowStartupLocation.CenterScreen;
        if(CaptureTest){options.ShowActivated=false;options.ShowInTaskbar=false;options.Position=new Point(-3200,-2200);options.StartupLocation=WindowStartupLocation.Manual;}
    }
}



