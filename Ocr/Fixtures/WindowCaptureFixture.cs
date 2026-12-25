using System.Runtime.InteropServices;
using NeoBPSys.AwAUI.Ocr;
internal static partial class WindowCaptureFixture
{
    [LibraryImport("user32.dll",EntryPoint="CreateWindowExW",StringMarshalling=StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint exStyle,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint instance,nint param);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [LibraryImport("user32.dll")] private static partial int DestroyWindow(nint hwnd);
    [LibraryImport("user32.dll",EntryPoint="SetWindowTextW",StringMarshalling=StringMarshalling.Utf16)] private static partial int SetWindowText(nint hwnd,string text);
    public static void Test(Action<bool,string> check)
    {
      if(!OperatingSystem.IsWindows())return;
      // Self-created synthetic window, placed offscreen, never captures real user apps.
      const string title="NeoBP synthetic capture test";
      var handle=CreateWindowEx(0x08000080,"STATIC",title,0x90000001,-20000,-20000,640,360,0,0,0,0);
      if(handle==0){check(false,"create isolated synthetic HWND");return;}
      try{
        var tid=GetWindowThreadProcessId(handle,out var pid);
        var source=new ExplicitWindowFrameSource(new(handle,pid,tid,title));
        try{var frame=source.CaptureOnCallingThreadForOwnedFixture();check(frame.Width==640&&frame.Height==360&&frame.Gray.Distinct().Count()>1,"selected synthetic HWND PrintWindow gray frame");}
        catch(Exception ex){Console.WriteLine("CAPTURE ERROR "+ex.Message);check(false,"selected synthetic HWND PrintWindow gray frame");}
        SetWindowText(handle,"Renamed synthetic capture");
        try{source.CaptureOnCallingThreadForOwnedFixture();check(false,"window title identity revalidation");}
        catch(InvalidOperationException){check(true,"window title identity revalidation");}
      }finally{DestroyWindow(handle);}
    }
}
