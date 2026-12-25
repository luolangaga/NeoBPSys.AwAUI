using AwAUI;
using System.Net;
using System.Net.Sockets;
using neo_bpsys_wpf.Core;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    void BeginStaticExtensionProof(){
        if(!NeoApplication.CaptureTest||InitialPage!="extensions-proof"||Environment.GetEnvironmentVariable("NEOBP_EXTENSIONS_FIXTURE_ROOT") is not {} output||Root?.Host?.Dispatcher is not {} dispatcher)return;
        Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
            async Task Ui(Func<Task> action){var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(async()=>{try{await action();t.SetResult();}catch(Exception e){t.SetException(e);}});await t.Task.WaitAsync(TimeSpan.FromSeconds(60));}
            Task Do(Action action)=>Ui(()=>{action();return Task.CompletedTask;});
            void Check(bool value,string label){if(!value)throw new InvalidOperationException(label);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+label+Environment.NewLine);}
            try{
                await Task.Delay(900);
                await Do(()=>{Go("extensions",false);Check(GetExtensions().Count==5,"five static extensions registered");Check(GetExtensions().All(x=>x.Enabled.Peek()),"all five default enabled");Check(stopwatchModule is null&&!IsTeamJsonMakerEditorAllocated&&webStream is null&&!IsViewer3DAllocated,"startup allocates no extension services");});
                await Do(()=>{selectedExtension.Value="teams";_=TeamJsonMakerPage();Check(IsTeamJsonMakerEditorAllocated,"team editor lazy allocate");});
                await Ui(()=>SetExtension(GetExtensions().Single(x=>x.Id=="teams"),false));
                await Do(()=>Check(!IsTeamJsonMakerEditorAllocated&&selectedExtension.Peek()=="","disable releases editor, returns to list"));
                await Do(()=>{var module=GetStopwatch();module.ShowOverlay();Check(module.IsShowing,"actual stopwatch overlay opens");Check(module.OverlayWindow is not null,"native stopwatch window allocated");});
                await Ui(()=>SetExtension(GetExtensions().Single(x=>x.Id=="stopwatch"),false));
                await Do(()=>Check(stopwatchModule is null,"stopwatch disabled and disposed"));
                await Do(()=>{OpenMotionStudio();Check(motionStudioWindow is not null,"actual Motion Studio window allocated");});
                await Ui(()=>SetExtension(GetExtensions().Single(x=>x.Id=="motion"),false));
                await Do(()=>Check(motionStudioWindow is null,"Motion Studio window disposed"));
                var tcp=new TcpListener(IPAddress.Loopback,0);tcp.Start();int port=((IPEndPoint)tcp.LocalEndpoint).Port;tcp.Stop();
                await Ui(async()=>{webPort.Value=port.ToString();await StartWebStream();Check(webStream is {IsRunning:true},"actual WebRenderer sidecar started");});
                await Ui(()=>SetExtension(GetExtensions().Single(x=>x.Id=="web"),false));
                await Do(()=>Check(webStream is null&&!webBusy.Peek(),"WebRenderer sidecar disposed"));
                await Ui(async()=>{await StartWebStream();Check(webStream is null,"disabled WebRenderer cannot restart");});
                await Do(()=>{_=Viewer3DPage();viewer3DPort.Value=port.ToString();Viewer3DStart();Check(IsViewer3DRunning,"3DViewer real service started");});
                using(var http=new System.Net.Http.HttpClient()){Check((await http.GetAsync($"http://localhost:{port}/api/characters")).IsSuccessStatusCode,"3DViewer live characters HTTP endpoint");}
                await Ui(()=>SetExtension(GetExtensions().Single(x=>x.Id=="viewer3d"),false));
                await Do(()=>Check(!IsViewer3DAllocated&&!IsViewer3DRunning,"3DViewer disabled and disposed"));
                var rebound=new TcpListener(IPAddress.Loopback,port);rebound.Start();rebound.Stop();Check(true,"3DViewer stop releases port");
                await Do(()=>{var saved=GameJson.ReadSettings(File.ReadAllText(Path.Combine(AppConstants.AppDataPath,"Settings.json")));Check(!saved.ExtensionWebRendererEnabled&&!saved.ExtensionTeamJsonMakerEnabled&&!saved.ExtensionGameStopwatchEnabled&&!saved.ExtensionMotionStudioEnabled&&!saved.ExtensionViewer3DEnabled,"all five disabled flags persisted via generated JSON");});
                await Ui(async()=>{foreach(var entry in GetExtensions())await SetExtension(entry,true);});
                await Do(()=>{var saved=GameJson.ReadSettings(File.ReadAllText(Path.Combine(AppConstants.AppDataPath,"Settings.json")));Check(saved.ExtensionWebRendererEnabled&&saved.ExtensionTeamJsonMakerEnabled&&saved.ExtensionGameStopwatchEnabled&&saved.ExtensionMotionStudioEnabled&&saved.ExtensionViewer3DEnabled,"all five enabled flags persisted");Check(stopwatchModule is null&&!IsTeamJsonMakerEditorAllocated&&webStream is null&&motionStudioWindow is null&&!IsViewer3DAllocated,"enabling does not allocate resources");});
                File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
            }catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}
            finally{dispatcher.Post(()=>HostWindow?.Close());}
        });
    }
}