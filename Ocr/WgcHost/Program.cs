using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

internal static partial class Program
{
    [LibraryImport("combase.dll")]private static partial int RoInitialize(uint initType);
    [LibraryImport("combase.dll")]private static partial void RoUninitialize();
    [LibraryImport("combase.dll",StringMarshalling=StringMarshalling.Utf16)]private static partial int WindowsCreateString(string str,uint len,out nint result);
    [LibraryImport("combase.dll")]private static partial int WindowsDeleteString(nint str);
    [LibraryImport("combase.dll")]private static partial int RoGetActivationFactory(nint type,ref Guid iid,out nint factory);
    [LibraryImport("d3d11.dll")]private static unsafe partial int D3D11CreateDevice(nint adapter,int driver,nint software,uint flags,nint featureLevels,uint levelCount,uint sdkVersion,out nint device,nint level,nint context);
    [LibraryImport("d3d11.dll")]private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice,out nint graphicsDevice);
    [LibraryImport("user32.dll")]private static partial uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [LibraryImport("user32.dll")]private static partial int IsWindow(nint hwnd);
    [LibraryImport("user32.dll")]private static partial int IsWindowVisible(nint hwnd);
    [LibraryImport("user32.dll")]private static partial int IsIconic(nint hwnd);
    [LibraryImport("user32.dll",EntryPoint="GetWindowTextW")]private static unsafe partial int GetWindowText(nint hwnd,char* b,int n);
    [LibraryImport("user32.dll")]private static partial int GetClientRect(nint hwnd,out Rect r);
    [LibraryImport("user32.dll")]private static partial int ClientToScreen(nint hwnd,ref Pt p);
    [LibraryImport("dwmapi.dll")]private static partial int DwmGetWindowAttribute(nint hwnd,uint attr,out Rect r,uint cb);
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct Pt{public int X,Y;}
    static unsafe string Title(nint hwnd){char* s=stackalloc char[512];int n=GetWindowText(hwnd,s,512);return n>0?new(s,0,n):"";}
    static unsafe uint Release(nint p)=>p==0?0:((delegate* unmanaged[Stdcall]<nint,uint>)(*(nint**)p)[2])(p);
    static unsafe nint Query(nint p,Guid iid){nint q=0;Check(((delegate* unmanaged[Stdcall]<nint,Guid*,nint*,int>)(*(nint**)p)[0])(p,&iid,&q));return q;}
    static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    static unsafe GraphicsCaptureItem Item(nint hwnd)
    {
        string name="Windows.Graphics.Capture.GraphicsCaptureItem";Check(WindowsCreateString(name,(uint)name.Length,out var hs));
        nint factory=0,item=0;
        try{
            Guid interop=new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");Check(RoGetActivationFactory(hs,ref interop,out factory));
            Guid iid=new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
            Check(((delegate* unmanaged[Stdcall]<nint,nint,Guid*,nint*,int>)(*(nint**)factory)[3])(factory,hwnd,&iid,&item));
            return GraphicsCaptureItem.FromAbi(item);
        }finally{Release(item);Release(factory);WindowsDeleteString(hs);}
    }
    static IDirect3DDevice Device()
    {
        int hr=D3D11CreateDevice(0,1,0,0x20,0,0,7,out var native,0,0);
        if(hr<0)Check(D3D11CreateDevice(0,5,0,0x20,0,0,7,out native,0,0));
        nint dxgi=0,projected=0;
        try{dxgi=Query(native,new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out projected));
            return MarshalInterface<IDirect3DDevice>.FromAbi(projected);
        }finally{Release(projected);Release(dxgi);Release(native);}
    }
    static bool Valid(nint hwnd,uint pid,uint tid,string title)=>IsWindow(hwnd)!=0&&IsWindowVisible(hwnd)!=0&&IsIconic(hwnd)==0&&GetWindowThreadProcessId(hwnd,out var actual)==tid&&actual==pid&&Title(hwnd)==title;
    static int Main(string[] args)
    {
      if(args.Length<4||args.Length>5||!long.TryParse(args[0],out var handle)||!uint.TryParse(args[1],out var pid)||!uint.TryParse(args[2],out var tid))return 2;
      var hwnd=(nint)handle;string title=args[3];
      if(!Valid(hwnd,pid,tid,title))return 3;
      var hr=RoInitialize(1);
      if(hr<0){Console.Error.WriteLine("WinRT initialization failure");return 4;}
      try{
          if(!GraphicsCaptureSession.IsSupported())throw new InvalidOperationException("WGC unsupported.");
          using var device=Device();
          var item=Item(hwnd);var size=item.Size;
          if(size.Width<=0||size.Height<=0||(long)size.Width*size.Height>24_000_000)throw new InvalidOperationException("Invalid capture size.");
          using var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);
          using var session=pool.CreateCaptureSession(item);
          session.IsCursorCaptureEnabled=false;
          // Preserve the system capture indicator. Never hide user-visible capture consent cues.
          session.StartCapture();
          bool streaming=args.Length==5&&args[4]=="--stream";
          using var stdin=Console.OpenStandardInput();using var stdout=Console.OpenStandardOutput();using var writer=new BinaryWriter(stdout,System.Text.Encoding.UTF8,true);
          do {
          if(streaming&&stdin.ReadByte()!=1)break;
          if(!Valid(hwnd,pid,tid,title))throw new InvalidOperationException("Selected window identity changed.");
          Direct3D11CaptureFrame? frame=null;
          var start=Environment.TickCount64;
          while(frame==null&&Environment.TickCount64-start<3000){Thread.Sleep(35);frame=pool.TryGetNextFrame();}
          if(frame==null){if(!Valid(hwnd,pid,tid,title))throw new InvalidOperationException("Selected window identity changed.");if(!streaming)throw new TimeoutException("WGC frame unavailable.");writer.Write(0);writer.Write(0);writer.Flush();continue;}
          for(int i=0;i<4;i++){var next=pool.TryGetNextFrame();if(next==null)break;frame.Dispose();frame=next;}
          if(frame.ContentSize.Width!=size.Width||frame.ContentSize.Height!=size.Height)
          {
              size=frame.ContentSize;frame.Dispose();
              if(size.Width<=0||size.Height<=0||(long)size.Width*size.Height>24_000_000)throw new InvalidOperationException("Invalid resized capture.");
              pool.Recreate(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);
              if(!streaming)throw new InvalidOperationException("Window resized during capture.");
              writer.Write(0);writer.Write(0);writer.Flush();continue;
          }
          using(frame){
             if(!Valid(hwnd,pid,tid,title))throw new InvalidOperationException("Selected window identity changed.");
             using var bmp=SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface).AsTask().GetAwaiter().GetResult();
             int w=Math.Min(bmp.PixelWidth,frame.ContentSize.Width),h=Math.Min(bmp.PixelHeight,frame.ContentSize.Height);
             int stride=bmp.PixelWidth*4;
             if(w<=0||h<=0||(long)bmp.PixelWidth*bmp.PixelHeight>24_000_000)throw new InvalidOperationException("Invalid WGC bitmap.");
             using var converted=SoftwareBitmap.Convert(bmp,BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore);
             var buffer=new Windows.Storage.Streams.Buffer((uint)(converted.PixelWidth*converted.PixelHeight*4));converted.CopyToBuffer(buffer);buffer.Length=buffer.Capacity;
             var bytes=new byte[buffer.Length];using(var reader=DataReader.FromBuffer(buffer))reader.ReadBytes(bytes);
             int x=0,y=0;
             // WGC includes the window border; crop to original client-area coordinates.
             if(GetClientRect(hwnd,out var client)!=0&&DwmGetWindowAttribute(hwnd,9,out var bounds,16)==0){
                Pt origin=default;if(ClientToScreen(hwnd,ref origin)!=0){
                   int sx=origin.X-bounds.Left,sy=origin.Y-bounds.Top,cw=client.Right-client.Left,ch=client.Bottom-client.Top;
                   if(sx>=0&&sy>=0&&sx+cw<=w&&sy+ch<=h){x=sx;y=sy;w=cw;h=ch;}
                }
             }
             var gray=new byte[checked(w*h)];byte min=255,max=0;
             for(int j=0;j<h;j++)for(int i=0;i<w;i++){int p=(y+j)*stride+(x+i)*4;byte value=(byte)((29*bytes[p]+150*bytes[p+1]+77*bytes[p+2]+128)>>8);gray[j*w+i]=value;min=Math.Min(min,value);max=Math.Max(max,value);}
             if(max-min<4||!Valid(hwnd,pid,tid,title))throw new InvalidOperationException("WGC source blank or changed.");
             writer.Write(w);writer.Write(h);writer.Write(gray);writer.Flush();
          }
          }while(streaming);
          return 0;
      }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
      finally{RoUninitialize();}
    }
}
