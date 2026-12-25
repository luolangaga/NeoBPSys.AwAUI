using System.Runtime.InteropServices;
using AwAUI.UI;
namespace NeoBPSys.AwAUI;
internal static partial class NativeWindowActions
{
    const uint SWP_NOSIZE=0x1,SWP_NOMOVE=0x2,SWP_NOACTIVATE=0x10;
    const int GWL_EXSTYLE=-20;const long WS_EX_TOPMOST=0x8;
    [LibraryImport("user32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd,nint insertAfter,int x,int y,int cx,int cy,uint flags);
    [LibraryImport("user32.dll",EntryPoint="GetWindowLongPtrW",SetLastError=true)]
    private static partial nint GetWindowLongPtr(nint hwnd,int index);
    public static bool ReadTopmost(Window window){if(OperatingSystem.IsWindows()&&window.Host?.Window.TryGetPlatformHandle() is {HandleDescriptor:"HWND",IsValid:true} native)return (GetWindowLongPtr(native.Handle,GWL_EXSTYLE).ToInt64()&WS_EX_TOPMOST)!=0;return window.Topmost;}
    public static bool SetTopmost(Window window,bool desired,out bool actual)
    {
        // Update matching AwA window options too; Win32 result is authoritative.
        window.Topmost=desired;
        if(OperatingSystem.IsWindows()&&window.Host?.Window.TryGetPlatformHandle() is {HandleDescriptor:"HWND",IsValid:true} native){
            bool changed=SetWindowPos(native.Handle,new nint(desired?-1:-2),0,0,0,0,SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE);
            actual=(GetWindowLongPtr(native.Handle,GWL_EXSTYLE).ToInt64()&WS_EX_TOPMOST)!=0;
            if(!changed||actual!=desired)window.Topmost=actual;
            return actual==desired;
        }
        actual=window.Topmost;return actual==desired;
    }
}
