using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;
using System.Runtime.InteropServices;
sealed class Surface(bool transparent):Component{
    public UIRoot? OwnedRoot=>Root;
    protected override void OnMount(){if(transparent&&Root?.RootElement is {} e){e.SetStyleOverride("background-color","transparent");e.SetStyleOverride("background","transparent");}}
    protected override Node Build()=>new Div{Style="width:100%;height:100%;background:"+(transparent?"transparent":"#355080")+";",Children=[new Div{Style="position:absolute;left:50px;top:50px;width:50px;height:50px;background:#ff0000;"}]};
}
sealed class Probe:Component
{
    [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint FindWindowW(string? cls,string title);
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint hwnd,out Rect rect);
    [DllImport("user32.dll")]static extern nint SendMessageW(nint hwnd,uint msg,nint w,nint l);
    [DllImport("user32.dll")]static extern int GetWindowLongW(nint hwnd,int index);
    [DllImport("user32.dll")]static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint hwnd,out uint process);
    static nint Pack(int x,int y)=>(nint)(uint)(ushort)x|((nint)(uint)(ushort)y<<16);
    protected override Node Build()=>new Text("Offscreen native hit-test fixture");
    protected override void OnMount(){
        var dispatcher=Root!.Host!.Dispatcher;
        _=Task.Run(async()=>{
            async Task Do(Action action){var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{action();done.SetResult();}catch(Exception e){done.SetException(e);}});await done.Task.WaitAsync(TimeSpan.FromSeconds(10));}
            Console.WriteLine("HIT ENUM "+string.Join(",",Enum.GetNames<WindowHitTestKind>())); int count=0;void Check(bool yes,string label){if(!yes)throw new Exception(label);count++;Console.WriteLine("PASS "+label);}
            try{
                foreach(bool alpha in new[]{true,false}){
                    Window? window=null;Surface? surface=null;string title="NeoBP-Own-Caption-"+Guid.NewGuid().ToString("N");nint hwnd=0;
                    int calls=0;Rect before=default,after=default;Point oldPos=default;
                    await Do(()=>{surface=new Surface(alpha);window=new Window(new WindowOptions{Title=title,Size=new Size(320,180),Position=new Point(-3500,-2000),StartupLocation=WindowStartupLocation.Manual,CanActivate=false,ShowActivated=false,ShowInTaskbar=false,Topmost=false,Resizable=false,Decorations=WindowDecorations.None,TransparentBackground=alpha});window.Content=surface;window.Show();});
                    await Task.Delay(450);
                    await Do(()=>{hwnd=FindWindowW(null,title);Check(hwnd!=0,"fixture own HWND created, alpha="+alpha);GetWindowThreadProcessId(hwnd,out uint process);Check(process==Environment.ProcessId,"HWND belongs only to this process");Check(GetWindowRect(hwnd,out before),"actual native rectangle");Check((GetWindowLongW(hwnd,-16)&0x00040000)==0,"no resizing border on original-equivalent window");
                        oldPos=window!.Position;var center=Pack((before.Left+before.Right)/2,(before.Top+before.Bottom)/2);
                        int baseline=(int)SendMessageW(hwnd,0x84,0,center);Console.WriteLine("BASELINE WM_NCHITTEST="+baseline+" alpha="+alpha);
                        window!.NonClientHitTest=_=>{calls++;return WindowHitTestKind.Caption;};
                        int changed=(int)SendMessageW(hwnd,0x84,0,center);
                        Check(changed==2&&calls>0,"actual HWND WM_NCHITTEST dispatch maps full canvas to HTCAPTION alpha="+alpha);
                        Check((int)SendMessageW(hwnd,0x84,0,Pack(before.Left+2,before.Top+2))==2,"outer canvas remains caption not resize, alpha="+alpha);
                        // Only move the fixture HWND by direct SetWindowPos. Do not enter the Windows
                        // modal mouse move loop or inject global mouse, keyboard or cursor coordinates.
                        Check(SetWindowPos(hwnd,0,before.Left+48,before.Top+36,0,0,0x0001|0x0004|0x0010),"native window move issued without activation");
                        Check(GetWindowRect(hwnd,out after)&&after.Left==before.Left+48&&after.Top==before.Top+36&&after.Right-after.Left==before.Right-before.Left&&after.Bottom-after.Top==before.Bottom-before.Top,"actual position changes, fixed-size preserved, alpha="+alpha);
                    });
                    await Task.Delay(150);
                    await Do(()=>{
                                                var now=window!.Position;double dpi=GetDpiForWindow(hwnd)/96.0;
                        Console.WriteLine($"POSITION DPI={dpi}, old={oldPos}, moved={now}, pxDelta=48,36");
                        Check(Math.Abs((now.X-oldPos.X)*dpi-48)<1.1&&Math.Abs((now.Y-oldPos.Y)*dpi-36)<1.1,"Window.Position reflects actual logical movement");
                        window.Hide();
                        Check(!IsWindowVisible(hwnd)&&FindWindowW(null,title)==hwnd,"Hide retains same invisible native HWND");
                        window.Show();
                        Check(IsWindowVisible(hwnd)&&FindWindowW(null,title)==hwnd,"Show restores same native HWND");
                        Check(GetWindowRect(hwnd,out var restored)&&restored.Left==after.Left&&restored.Top==after.Top&&restored.Right==after.Right&&restored.Bottom==after.Bottom,"Hide/Show retains native location and size");
                        if(surface!.OwnedRoot is not {} root)throw new Exception("owned root missing");
                        using var snapshot=root.CaptureSnapshot(1)??throw new Exception("owned surface capture unavailable");
                        var pixels=snapshot.ToRgbaUnpremultiplied();
                        Console.WriteLine($"OWNED SNAPSHOT alpha={alpha}: {snapshot.Width}x{snapshot.Height}, cornerA={pixels[3]}, maxA={Enumerable.Range(0,pixels.Length/4).Max(i=>(int)pixels[i*4+3])}");
                        if(alpha)Check(pixels[3]==0&&Enumerable.Range(0,pixels.Length/4).Any(i=>pixels[i*4+3]==255),"transparent canvas alpha-zero and opaque content retained in app-owned surface");
                        else Check(pixels[3]==255,"non-transparent layout retains opacity");
                        Check((int)SendMessageW(hwnd,0x84,0,Pack(after.Left+10,after.Top+10))==2,"caption remains active after native move");
                        bool wasClosed=false;Func<bool> veto=()=>{window.Hide();return false;};window!.Closing+=veto;window.Closed+=_=>wasClosed=true;window.Close();Check(!wasClosed&&!IsWindowVisible(hwnd)&&FindWindowW(null,title)==hwnd,"Closing false veto preserves HWND and hides");window.Closing-=veto;window.Close();Check(wasClosed,"final deliberate Close releases window");
                    });
                }
                Console.WriteLine($"PASS {count}/{count} fixed-size native HWND and app-owned visible/alpha assertions; no global input");
            }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
            finally{await Do(()=>HostWindow?.Close());}
        });
    }
}
sealed class App:Application{
 protected override Node CreateMainView()=>new Probe();
 protected override void ConfigureMainWindow(WindowOptions o){o.Title="NeoBP Own Fixture";o.Size=new Size(300,200);o.Position=new Point(-3600,-2200);o.StartupLocation=WindowStartupLocation.Manual;o.ShowActivated=false;o.ShowInTaskbar=false;}
}
class Program{static int Main(string[] args)=>AwAppBuilder.Create().Run<App>(args);}


