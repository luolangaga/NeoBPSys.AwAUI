using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NeoBPSys.AwAUI.Ocr;

/// <summary>Only selected HWND, never a desktop screen capture. Identity is revalidated every frame.</summary>
public sealed record WindowCaptureTarget(nint Handle,uint ProcessId,uint ThreadId,string Title)
{
    public string DisplayName=>$"{Title} (PID {ProcessId})";
}

public sealed partial class ExplicitWindowFrameSource(WindowCaptureTarget target) : ISelectedFrameSource
{
    public string SourceDisplayName=>target.DisplayName;
    public Task<OcrFrame> CaptureSelectedAsync(CancellationToken cancellationToken=default)=>
        Task.Run(()=>Capture(cancellationToken),cancellationToken);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] private struct Bmi
    {
        public uint Size;public int Width,Height;public ushort Planes,Bits;
        public uint Compression,SizeImage;public int Xppm,Yppm;public uint Used,Important;
    }
    [LibraryImport("user32.dll")] private static partial int IsWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int IsWindowVisible(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int IsIconic(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int IsHungAppWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [LibraryImport("user32.dll")] private static partial int GetClientRect(nint hwnd,out NativeRect rect);
    [LibraryImport("user32.dll")] private static partial int PrintWindow(nint hwnd,nint hdc,uint flags);
    [LibraryImport("user32.dll",EntryPoint="GetWindowTextW")] private static unsafe partial int GetWindowText(nint hwnd,char* buffer,int count);
    [LibraryImport("user32.dll")] private static unsafe partial int EnumWindows(delegate* unmanaged[Stdcall]<nint,nint,int> callback,nint parameter);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint hdc);
    [LibraryImport("gdi32.dll")] private static partial nint CreateDIBSection(nint hdc,ref Bmi bmi,uint usage,out nint bits,nint section,uint offset);
    [LibraryImport("gdi32.dll")] private static partial nint SelectObject(nint hdc,nint obj);
    [LibraryImport("gdi32.dll")] private static partial int DeleteDC(nint hdc);
    [LibraryImport("gdi32.dll")] private static partial int DeleteObject(nint obj);
    static unsafe string GetTitle(nint hwnd){char* text=stackalloc char[512];int n=GetWindowText(hwnd,text,512);return n>0?new string(text,0,n):"";}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    static int AddWindow(nint handle,nint data)
    {
        try{
            if(IsWindowVisible(handle)==0||IsIconic(handle)!=0)return 1;
            uint thread=GetWindowThreadProcessId(handle,out uint pid);if(thread==0||pid==Environment.ProcessId)return 1;
            string title=GetTitle(handle);
            if(!string.IsNullOrWhiteSpace(title)&&GCHandle.FromIntPtr(data).Target is List<WindowCaptureTarget> targets)
                targets.Add(new(handle,pid,thread,title));
        }catch{ /* callback must not throw across unmanaged boundary */ }
        return 1;
    }
    /// <summary>Invoke only when the director explicitly opens the window chooser.</summary>
    public static unsafe IReadOnlyList<WindowCaptureTarget> EnumerateVisibleWindows()
    {
        if(!OperatingSystem.IsWindows())return [];
        var windows=new List<WindowCaptureTarget>();var reference=GCHandle.Alloc(windows);
        try{EnumWindows(&AddWindow,GCHandle.ToIntPtr(reference));}
        finally{reference.Free();}
        return windows.OrderBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    void ValidateTarget()
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("窗口画面仅支持 Windows。");
        if(target.Handle==0||IsWindow(target.Handle)==0||IsWindowVisible(target.Handle)==0||IsIconic(target.Handle)!=0)
            throw new InvalidOperationException("选定窗口已关闭、隐藏或最小化，请恢复窗口后重新选择。");
        if(IsHungAppWindow(target.Handle)!=0)throw new InvalidOperationException("The selected game window is not responding; capture stopped.");
        if(GetWindowThreadProcessId(target.Handle,out var pid)!=target.ThreadId||pid!=target.ProcessId||!string.Equals(GetTitle(target.Handle),target.Title,StringComparison.Ordinal))
            throw new InvalidOperationException("选定窗口身份已改变，请重新选择，不会采集其他窗口。");
    }
    public OcrFrame CaptureOnCallingThreadForOwnedFixture(){if(target.ProcessId!=Environment.ProcessId)throw new InvalidOperationException("Only the fixture\u0027s own HWND may be captured synchronously.");return Capture(CancellationToken.None);}
    unsafe OcrFrame Capture(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();ValidateTarget();
        if(GetClientRect(target.Handle,out var rect)==0)throw new InvalidOperationException("无法读取选定窗口的客户区。");
        int w=rect.Right-rect.Left,h=rect.Bottom-rect.Top;OcrFrame.ValidateSize(w,h);
        var bitmapInfo=new Bmi{Size=40,Width=w,Height=-h,Planes=1,Bits=32};
        var dc=CreateCompatibleDC(0);if(dc==0)throw new InvalidOperationException("无法建立本地捕获缓冲区。");
        nint bmp=0,old=0;
        try{
            bmp=CreateDIBSection(dc,ref bitmapInfo,0,out var bits,0,0);
            if(bmp==0||bits==0)throw new InvalidOperationException("无法创建本地窗口缓冲区。");
            old=SelectObject(dc,bmp);if(old==0||old==-1)throw new InvalidOperationException("Unable to select local capture bitmap.");
            // PW_CLIENTONLY | PW_RENDERFULLCONTENT: request rendering solely from the nominated HWND.
            // There is deliberately no BitBlt-desktop fallback or occluding-window capture.
            var rgba=new Span<byte>((void*)bits,checked(w*h*4));rgba.Clear();
            if(PrintWindow(target.Handle,dc,3)==0)throw new InvalidOperationException("该窗口不支持 PrintWindow 捕获。");
            token.ThrowIfCancellationRequested();ValidateTarget();
            var gray=new byte[checked(w*h)];byte min=255,max=0;
            for(int i=0,j=0;i<gray.Length;i++,j+=4){byte v=(byte)((77*rgba[j+2]+150*rgba[j+1]+29*rgba[j]+128)>>8);gray[i]=v;if(v<min)min=v;if(v>max)max=v;}
            if(max-min<4)throw new InvalidOperationException("捕获结果为空白，该图形窗口可能需要 Windows Graphics Capture 后端。");
            return new(w,h,gray);
        }
        finally{if(old!=0&&old!=-1)SelectObject(dc,old);if(bmp!=0)DeleteObject(bmp);DeleteDC(dc);}
    }
}
