using System.Runtime.InteropServices;
using NeoBPSys.AwAUI.Ocr;
internal static partial class WindowCaptureFixture
{
    [LibraryImport("user32.dll",EntryPoint="CreateWindowExW",StringMarshalling=StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint exStyle,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint instance,nint param);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [LibraryImport("user32.dll")] private static partial int DestroyWindow(nint hwnd);
    [LibraryImport("user32.dll",EntryPoint="SetWindowTextW",StringMarshalling=StringMarshalling.Utf16)] private static partial int SetWindowText(nint hwnd,string text);
    [StructLayout(LayoutKind.Sequential)]struct Message{public nint hwnd;public uint msg;public nuint wp;public nint lp;public uint time;public int x,y;public uint reserved;}
    [LibraryImport("user32.dll",EntryPoint="PeekMessageW")]private static partial int PeekMessage(out Message msg,nint hwnd,uint from,uint to,uint remove);
    [LibraryImport("user32.dll")]private static partial int TranslateMessage(ref Message msg);
    [LibraryImport("user32.dll",EntryPoint="DispatchMessageW")]private static partial nint DispatchMessage(ref Message msg);
    [LibraryImport("user32.dll")]private static partial int UpdateWindow(nint hwnd);
    public static void Test(Action<bool,string> check,string? helper=null)
    {
      if(!OperatingSystem.IsWindows())return;
      // Self-created synthetic window, placed offscreen, never captures real user apps.
      const string title="NeoBP synthetic capture test";
      var handle=CreateWindowEx(0x08000080,"STATIC",title,0x90000001,-20000,-20000,640,360,0,0,0,0);
      if(handle==0){check(false,"create isolated synthetic HWND");return;}
      try{
        UpdateWindow(handle);
        while(PeekMessage(out var initial,handle,0,0,1)!=0){TranslateMessage(ref initial);DispatchMessage(ref initial);}
        var tid=GetWindowThreadProcessId(handle,out var pid);
        var source=new ExplicitWindowFrameSource(new(handle,pid,tid,title));
        try{var frame=source.CaptureOnCallingThreadForOwnedFixture();check(frame.Width==640&&frame.Height==360&&frame.Gray.Distinct().Count()>1,"selected synthetic HWND PrintWindow gray frame");}
        catch(Exception ex){Console.WriteLine("CAPTURE ERROR "+ex.Message);check(false,"selected synthetic HWND PrintWindow gray frame");}
        if(helper!=null){
            try {
                using var wgc=new WgcSelectedWindowFrameSource(new(handle,pid,tid,title),helper);
                var operation=wgc.CaptureSelectedAsync();
                // Pump only messages belonging to the self-created isolated test window.
                while(!operation.IsCompleted){while(PeekMessage(out var message,handle,0,0,1)!=0){TranslateMessage(ref message);DispatchMessage(ref message);}Thread.Sleep(10);}
                var frame=operation.GetAwaiter().GetResult();check(frame.Gray.Distinct().Count()>1,"selected synthetic WGC frame");
                var child=CreateWindowEx(0,"STATIC","Second independently rendered sample",0x50000001,40,60,520,80,handle,0,0,0);UpdateWindow(child);
                var second=wgc.CaptureSelectedAsync();
                while(!second.IsCompleted){while(PeekMessage(out var msg,handle,0,0,1)!=0){TranslateMessage(ref msg);DispatchMessage(ref msg);}Thread.Sleep(10);}
                try{var next=second.GetAwaiter().GetResult();check(next.Width==frame.Width&&next.Height==frame.Height,"same WGC session second fresh capture");}
                catch(NoFreshWgcFrameException){check(true,"same WGC session reports no new offscreen frame (no stale image)");}
                SetWindowText(handle,"Synthetic identity changed");
                var third=wgc.CaptureSelectedAsync();
                while(!third.IsCompleted){while(PeekMessage(out var msg,handle,0,0,1)!=0){TranslateMessage(ref msg);DispatchMessage(ref msg);}Thread.Sleep(10);}
                try{third.GetAwaiter().GetResult();check(false,"WGC changed title rejected");}catch(InvalidOperationException){check(true,"WGC changed title rejected");}
            }catch(Exception ex){Console.WriteLine("WGC SYNTHETIC ERROR "+ex.Message);check(false,"selected synthetic WGC frame");}
        }
        SetWindowText(handle,"Renamed synthetic capture");
        try{source.CaptureOnCallingThreadForOwnedFixture();check(false,"window title identity revalidation");}
        catch(InvalidOperationException){check(true,"window title identity revalidation");}
      }finally{DestroyWindow(handle);}
    }
}
