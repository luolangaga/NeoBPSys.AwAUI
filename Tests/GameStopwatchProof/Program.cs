using AwAUI;
using AwAUI.Desktop;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Plugins.GameStopwatch;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Buffers.Binary;
using System.Globalization;
if(args.Length!=2)throw new ArgumentException("Specify --service or --ui plus a private test output directory.");
string output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);
if(args[0]=="--service")return await ServiceProof.Run(output);
StopwatchProofApp.Output=output;
return AwAppBuilder.Create().Run<StopwatchProofApp>(args);
static class ServiceProof
{
 static int pass,fail;
 static void Check(bool b,string label){Console.WriteLine((b?"PASS ":"FAIL ")+label);if(b)pass++;else fail++;}
 public static async Task<int> Run(string output){
    string settings=Path.Combine(output,"ServiceSettings.json");File.WriteAllText(settings,"{\"TextColor\":\"#80ABCDEF\",\"FontFamilyName\":\"Arial\",\"FontSize\":42}");
    using(var s=new GameStopwatchService(settings)){
      Check(s.TextColor=="#80ABCDEF"&&s.FontSize==42&&s.WindowSize==320&&s.DisplayText=="00:00"&&!s.IsRunning,"legacy settings exact defaults and stopped startup");
      Check(GameStopwatchService.FormatElapsed(TimeSpan.FromMinutes(61)+TimeSpan.FromSeconds(9))=="61:09","original cumulative minutes not hour wrap");
      s.Start();await Task.Delay(1100);Check(s.Elapsed.TotalSeconds>=1&&s.DisplayText.StartsWith("00:01")&&s.IsRunning,"actual monotonic stopwatch elapsed");
      Check(s.VisualTickCount==0&&!s.VisualTimerActive,"hidden stopwatch advances with zero animation/visual ticks");
      int notifications=0;string last="";var sub=s.ObserveDisplay(value=>{Interlocked.Increment(ref notifications);last=value;});await Task.Delay(1150);Check(notifications>=2&&last!="00:00"&&s.VisualTimerActive,"visible timer leases actual text updates");
      sub.Dispose();await Task.Delay(300);long n=s.VisualTickCount;var before=s.Elapsed;await Task.Delay(1100);Check(s.VisualTickCount==n&&!s.VisualTimerActive&&s.Elapsed-before>=TimeSpan.FromSeconds(1),"hidden releases visual timer but precise clock continues");
      using var sub2=s.ObserveDisplay(value=>last=value);Check(last==s.DisplayText,"reopen observer catches exact current timestamp");
      s.Pause();var paused=s.Elapsed;await Task.Delay(400);Check(paused==s.Elapsed&&!s.IsRunning&&!s.VisualTimerActive,"pause freezes actual elapsed and timer");
      s.Start();await Task.Delay(300);Check(s.Elapsed>paused,"resume preserves elapsed");s.Reset();Check(s.Elapsed==TimeSpan.Zero&&s.DisplayText=="00:00"&&!s.IsRunning,"reset zero and stops");
      s.FontSize=-100;s.WindowSize=20000;Check(s.FontSize==12&&s.WindowSize==4096,"font/window lower upper clamps");
      s.FontSize=double.NaN;Check(s.FontSize==12,"invalid numeric setting not accepted");
      s.TextColor="#112233";Check(s.TextColor=="#FF112233","RGB compatibility normalizes ARGB");s.TextColor="bad";Check(s.TextColor=="#FF112233","invalid ARGB preserves old");
      s.FontSize=60;s.WindowSize=360;s.TextColor="#60112233";await Task.Delay(550);
      Check(File.ReadAllText(settings).Contains("#60112233")&&!Directory.GetFiles(output,"*.tmp").Any(),"debounced atomic final settings");
    }
    using(var s=new GameStopwatchService(settings)){Check(s.TextColor=="#60112233"&&s.FontSize==60&&s.WindowSize==360&&s.DisplayText=="00:00"&&!s.IsRunning,"reopen persists appearance only");}
    Console.WriteLine($"TOTAL {pass} PASS {fail} FAIL");return fail>0?1:0;
 }
}
public sealed class StopwatchProofApp:Application
{
 public static string Output="";
 protected override Node CreateMainView()=>new StopwatchProofView();
 protected override void ConfigureMainWindow(WindowOptions o){o.Title="Stopwatch fixture";o.Size=new Size(640,760);o.MinHeight=600;o.ShowActivated=false;o.ShowInTaskbar=false;o.StartupLocation=WindowStartupLocation.Manual;o.Position=new Point(-6500,-4500);}
}
public sealed partial class StopwatchProofView:Component
{
 readonly GameStopwatchModule module=new(Path.Combine(StopwatchProofApp.Output,"UiSettings.json"),true);
 Node? page;
 protected override Node Build()=>page??=module.CreateSettingsPage("zh-CN");
 protected override void OnMount(){
    if(Root?.Host is {} host)AwA.FluentUI.FluentControls.UseFluentUI(host);
    if(Root?.Host?.Dispatcher is not {} dispatcher)return;
    _=Task.Run(async()=>{
      string output=StopwatchProofApp.Output;int pass=0;
      async Task Do(Action action){var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{action();t.SetResult();}catch(Exception e){t.SetException(e);}});await t.Task.WaitAsync(TimeSpan.FromSeconds(12));}
      void Check(bool b,string name){if(!b)throw new InvalidOperationException(name);pass++;File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+name+Environment.NewLine);}
      Element? Find(Element parent,Func<Element,bool> condition){if(condition(parent))return parent;foreach(var child in parent.Children){var result=Find(child,condition);if(result!=null)return result;}return null;}
      Element? Id(string id)=>Find(Root!.RootElement,e=>e.Id==id);
      void Click(Element? el,string name){if(el==null)throw new InvalidOperationException("missing "+name);var root=Root!;var r=el.GetBoundingClientRect();var center=new Point(r.X+r.Width/2,r.Y+r.Height/2);var hit=root.Input.HitTester?.HitTest(center);bool within=false;for(var p=hit;p!=null;p=p.Parent)if(ReferenceEquals(p,el)){within=true;break;}Check(within,"actual root hit "+name);
        root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,center,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));
        root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,center,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));
        root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,center,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));}
      void Key(PhysicalKey key,KeyModifiers mod=KeyModifiers.None){Root!.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Down,key,mod,false,0,TimeSpan.FromMilliseconds(4)));Root.Input.DispatchKey(new RawKeyEvent(RawKeyEventType.Up,key,mod,false,0,TimeSpan.FromMilliseconds(5)));}
      async Task ClickId(string id){await Do(()=>Click(Id(id),id));await Task.Delay(350);}
      async Task Number(string id,string value){await Do(()=>{var el=Find(Id(id)??throw new InvalidOperationException(id),e=>e is InputElement);Click(el,id+" editor");Key(PhysicalKey.KeyA,KeyModifiers.Control);Root!.Input.DispatchTextInput(value);Key(PhysicalKey.Enter);});await Task.Delay(350);}
      nint Hwnd()=>module.OverlayWindow?.Host?.Window.TryGetPlatformHandle() is {HandleDescriptor:"HWND",IsValid:true} w?w.Handle:0;
      try{
         await Task.Delay(850);await Do(()=>Check(!module.Service.IsRunning&&module.Service.DisplayText=="00:00"&&Id("GameStopwatchStart")!=null,"actual settings startup"));
         await ClickId("GameStopwatchStart");await Task.Delay(1100);await Do(()=>Check(module.Service.IsRunning&&module.Service.Elapsed>=TimeSpan.FromSeconds(1)&&module.Service.VisualTickCount==0,"actual Start hidden logical clock without ticks"));
         await ClickId("GameStopwatchFrontWindow");nint hwnd=0;await Do(()=>{hwnd=Hwnd();Check(hwnd!=0&&Native.IsWindowVisible(hwnd)&&module.IsShowing,"actual visible transparent front HWND");Check((Native.GetWindowLongPtr(hwnd,-16).ToInt64()&0x00C00000)==0,"no caption border in native style");Check((Native.GetWindowLongPtr(hwnd,-20).ToInt64()&0x40000)==0,"no forced taskbar style");Check(module.Service.DisplayObserverCount==1,"one visible renderer lease");});
         await Task.Delay(1100);await Do(()=>Check(module.Service.VisualTickCount>0,"visible renderer ticks"));
         await ClickId("GameStopwatchPause");TimeSpan paused=default;await Do(()=>paused=module.Service.Elapsed);await Task.Delay(400);await Do(()=>Check(!module.Service.IsRunning&&module.Service.Elapsed==paused,"actual pause freezes precise elapsed"));
         await Do(()=>{var el=Id("GameStopwatchStart")!;el.Focus();Key(PhysicalKey.Space);});await Task.Delay(500);await Do(()=>Check(module.Service.IsRunning&&module.Service.Elapsed>paused,"actual keyboard Space resumes"));
         await ClickId("GameStopwatchFrontWindow");await Task.Delay(300);long ticks=0;TimeSpan old=default;await Do(()=>{ticks=module.Service.VisualTickCount;old=module.Service.Elapsed;Check(!module.IsShowing&&!Native.IsWindowVisible(hwnd)&&module.Service.DisplayObserverCount==0,"actual hide closes visual subscription but retains HWND");});
         await Task.Delay(1200);await Do(()=>Check(ticks==module.Service.VisualTickCount&&module.Service.Elapsed>old+TimeSpan.FromMilliseconds(1000),"hidden no visual ticks, monotonic continues"));
         await ClickId("GameStopwatchFrontWindow");await Do(()=>Check(Hwnd()==hwnd&&Native.IsWindowVisible(hwnd)&&module.Service.DisplayObserverCount==1,"show retains exact HWND capture identity"));
         await Number("GameStopwatchWidth","360");await Number("GameStopwatchFontSize","60");await Do(()=>Check(module.Service.WindowSize==360&&module.Service.FontSize==60,"actual keyboard NumberBoxes update appearance"));
         await Do(()=>{var cs=module.OverlayWindow?.Host?.Window.ClientSize??default;Check(Math.Abs(cs.Width-360)<2&&Math.Abs(cs.Height-91)<2,"actual HWND client DIP resized to width and font-derived height");});
         await ClickId("GameStopwatchColor");await Do(()=>{var spectrum=Find(Root!.RootElement,e=>e.HasClass("afu-spectrum"));Click(spectrum,"native color spectrum");});await Task.Delay(350);await Do(()=>Check(module.Service.TextColor!="#FFFFFFFF","actual spectrum interaction writes ARGB"));
         await ClickId("GameStopwatchColor");await Do(()=>Check(module.FontFamilies().Length>10,"actual installed system font enumeration"));
         string oldFont="";await Do(()=>{oldFont=module.Service.FontFamilyName;var font=Id("GameStopwatchFont")!;Click(font,"native system font selector");});await Task.Delay(500);await Do(()=>{Key(PhysicalKey.ArrowDown);Key(PhysicalKey.Enter);});await Task.Delay(500);await Do(()=>Check(module.Service.FontFamilyName!=oldFont,"actual selection commits a different installed font"));
         await Do(()=>{Save(Root!,Path.Combine(output,"Settings.png"));if(module.OverlayRoot is {} root)Save(root,Path.Combine(output,"Overlay.png"));Check(module.OverlayRoot!=null,"actual own overlay render root");});
         await ClickId("GameStopwatchReset");await Do(()=>Check(!module.Service.IsRunning&&module.Service.DisplayText=="00:00","actual reset to zero and stops"));
         await Do(()=>{module.Dispose();Check(!Native.IsWindowVisible(hwnd)&&module.Service.DisplayObserverCount==0&&!module.Service.VisualTimerActive,"disable dispose releases overlay and timers");});
         File.WriteAllText(Path.Combine(output,"FINISHED"),$"success: {pass}");
      }catch(Exception e){File.WriteAllText(Path.Combine(output,"ERROR.txt"),e.ToString());}
      finally{await Do(()=>HostWindow?.Close());}
    });
 }
 protected override void OnUnmount()=>module.Dispose();
 static void Save(UIRoot root,string path){
   using var bitmap=root.CaptureSnapshot(1)??throw new InvalidOperationException("app-owned render snapshot unavailable");
   var rgba=bitmap.ToRgbaUnpremultiplied();using var dest=new FileStream(path,FileMode.Create);
   dest.Write(new byte[]{137,80,78,71,13,10,26,10});
   void Chunk(string tag,byte[] bytes){Span<byte> word=stackalloc byte[4];BinaryPrimitives.WriteInt32BigEndian(word,bytes.Length);dest.Write(word);var name=System.Text.Encoding.ASCII.GetBytes(tag);dest.Write(name);dest.Write(bytes);uint crc=0xffffffff;foreach(var b in name.Concat(bytes)){crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}BinaryPrimitives.WriteUInt32BigEndian(word,~crc);dest.Write(word);}
   byte[] header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,bitmap.Width);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),bitmap.Height);header[8]=8;header[9]=6;Chunk("IHDR",header);
   using var data=new MemoryStream();using(var z=new System.IO.Compression.ZLibStream(data,System.IO.Compression.CompressionLevel.Fastest,true))for(int y=0;y<bitmap.Height;y++){z.WriteByte(0);z.Write(rgba,y*bitmap.Width*4,bitmap.Width*4);}Chunk("IDAT",data.ToArray());Chunk("IEND",[]);
 }
 static partial class Native{
    [LibraryImport("user32.dll")][return:MarshalAs(UnmanagedType.Bool)]public static partial bool IsWindowVisible(nint hwnd);
    [LibraryImport("user32.dll",EntryPoint="GetWindowLongPtrW")]public static partial nint GetWindowLongPtr(nint hwnd,int index);
 }
}

