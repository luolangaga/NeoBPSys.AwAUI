using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json.Nodes;
using AwAUI;
using AwAUI.UI;
using NeoBPSys.AwAUI.Frontend;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    void BeginFrontLayoutWebProof()
    {
        if(!NeoApplication.CaptureTest||InitialPage!="front-layout-web-proof"||
           Environment.GetEnvironmentVariable("NEOBP_FRONT_WEB_LAYOUT_FIXTURE_ROOT") is not {} output||
           Root?.Host?.Dispatcher is not {} dispatcher)return;
        Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
            var resume=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Ui(Func<Task> action){
                var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                dispatcher.Post(async()=>{try{await action();t.SetResult();}catch(Exception e){t.SetException(e);}});
                await t.Task.WaitAsync(TimeSpan.FromSeconds(45));
            }
            Task Do(Action action)=>Ui(()=>{action();return Task.CompletedTask;});
            void Check(bool value,string label){
                if(!value)throw new InvalidOperationException(label);
                File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+label+Environment.NewLine);
            }
            static JsonObject ExtractWindow(JsonObject bootstrap)=>((JsonArray)bootstrap["Windows"]!)
                .Select(x=>x!.AsObject()).Single(o=>o["FullWindowType"]!.GetValue<string>()=="BpWindow");
            static (double Width,double Left) Geometry(JsonObject window){
                var raw=window["Layout"]!;
                return (raw["WindowSettings"]!["WindowWidth"]!.GetValue<double>(),raw["ControlLayout"]!["Controls"]!["Timer"]!["Left"]!.GetValue<double>());
            }
            async Task<JsonObject> ReadMessage(ClientWebSocket socket,string type,Func<JsonObject,bool>? predicate=null){
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));var buffer=new byte[65536];
                for(int attempt=0;attempt<80;attempt++){
                    using var mem=new MemoryStream();WebSocketReceiveResult frame;
                    do{
                        frame=await socket.ReceiveAsync(buffer,timeout.Token);
                        if(frame.MessageType==WebSocketMessageType.Close)throw new IOException("Unexpected closed fixture socket");
                        mem.Write(buffer,0,frame.Count);if(mem.Length>192*1024*1024)throw new InvalidDataException("Fixture frame exceeds cap");
                    }while(!frame.EndOfMessage);
                    var msg=JsonNode.Parse(mem.ToArray())!.AsObject();
                    if(msg["type"]?.GetValue<string>()==type&&msg["payload"] is JsonObject payload&&(predicate?.Invoke(payload)??true))return payload;
                }
                throw new IOException("Missing fixture message: "+type);
            }
            Uri? baseUrl=null;
            using var http=new HttpClient(){Timeout=TimeSpan.FromSeconds(12)};
            async Task<JsonObject> HttpWindow()=>JsonNode.Parse(await http.GetStringAsync(new Uri(baseUrl!,"api/bootstrap/"+EncodeWebWindow("BpWindow"))))!.AsObject();
            async Task<JsonObject> Health()=>JsonNode.Parse(await http.GetStringAsync(new Uri(baseUrl!,"health")))!.AsObject();
            FrontedLayout Edited(double width,double left){
                var pkg=string.IsNullOrWhiteSpace(packageDir.Peek())?null:FrontedPackage.LoadDirectory(packageDir.Peek());
                var layout=LoadEditedLayout("BpWindow",EffectivePackageForKey("BpWindow",pkg));
                var doc=new FrontedDesignerDocument(layout);
                doc.SetWindow("WindowWidth",JsonValue.Create(width));var timer=layout.Controls.Single(c=>c.Name=="Timer");
                doc.Move("Timer",left,timer.Y);return doc.Layout;
            }
            using var first=new ClientWebSocket();
            using var second=new ClientWebSocket();
            try{
                await Task.Delay(800);
                int port;
                var probe=new TcpListener(IPAddress.Loopback,0);probe.Start();port=((IPEndPoint)probe.LocalEndpoint).Port;probe.Stop();
                await Ui(async()=>{Go("front",false);GoFrontTab(2,false);webPort.Value=port.ToString(System.Globalization.CultureInfo.InvariantCulture);await StartWebStream();baseUrl=webStream?.BrowserAddress;});
                Check(baseUrl is not null&&baseUrl.IsLoopback,"actual isolated Web sidecar and local browser HTTP started");
                var baseline=Geometry(await HttpWindow());
                long initialGeneration=(await Health())["generation"]!.GetValue<long>();
                var ws=new UriBuilder(baseUrl!){Scheme="ws",Path="/ws"}.Uri;
                await first.ConnectAsync(ws,CancellationToken.None);await second.ConnectAsync(ws,CancellationToken.None);
                await ReadMessage(first,"snapshot");await ReadMessage(second,"snapshot");
                Check(initialGeneration>0,"two real connected clients receive initial runtime snapshot");

                var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                string? pathA=null,pathB=null,savedPackage=null;
                await Do(()=>{
                    webBootstrapCommitBarrier=()=>{entered.TrySetResult();return resume.Task;};
                    pathA=CommitCurrentLayout("BpWindow",packageDir.Peek(),Edited(640,baseline.Left+11));savedPackage=packageDir.Peek();
                });
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                var afterA=await HttpWindow();
                Check(Geometry(afterA)==(640,baseline.Left+11),"first saved current layout visible through actual browser HTTP before old ACK continuation");
                Check(!string.IsNullOrEmpty(savedPackage)&&File.Exists(pathA)&&Path.GetFullPath(pathA!).StartsWith(Path.GetFullPath(savedPackage!)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"first builtin save activates real managed layout package");
                long generationA=(await Health())["generation"]!.GetValue<long>();
                // Commit a second save while the previous bootstrap ACK is deliberately paused.
                await Do(()=>pathB=CommitCurrentLayout("BpWindow",packageDir.Peek(),Edited(672,baseline.Left+29)));
                Check(pathB==pathA,"second Save updates same actual package window file, not a new Save As path");
                resume.TrySetResult();

                bool Latest(JsonObject boot)=>Geometry(ExtractWindow(boot))==(672,baseline.Left+29);
                var received=await Task.WhenAll(ReadMessage(first,"bootstrap.replace",Latest),ReadMessage(second,"bootstrap.replace",Latest));
                long g1=received[0]["Generation"]!.GetValue<long>(),g2=received[1]["Generation"]!.GetValue<long>();
                Check(g1==g2&&g1>generationA,"both already-connected clients consume same newer layout generation despite ACK race");
                Check(Geometry(await HttpWindow())==(672,baseline.Left+29),"latest actual browser HTTP matches saved control geometry and window size");
                Check(FrontedLayout.Load(pathB!).WindowWidth==672,"actual package on-disk layout saved with latest width");
                await Do(()=>Check(webMode==CurrentWebLayoutMode(),"host published revision precisely matches newest authoritative layout"));

                // Merely editing a draft must not mutate the package or published browser layout.
                await Do(()=>{_ = Edited(731,baseline.Left+99);});
                await Task.Delay(450);
                Check((await Health())["generation"]!.GetValue<long>()==g1&&Geometry(await HttpWindow())==(672,baseline.Left+29),"discarded unsaved draft does not alter live package or Web generation");

                await Do(()=>ActivateInstalledPackage(""));
                bool Builtin(JsonObject boot)=>Geometry(ExtractWindow(boot))==baseline;
                var reset=await Task.WhenAll(ReadMessage(first,"bootstrap.replace",Builtin),ReadMessage(second,"bootstrap.replace",Builtin));
                Check(reset.All(boot=>boot["ActivePackageId"]?.GetValue<string>()=="builtin")&&Geometry(await HttpWindow())==baseline,"restore builtin updates both existing browser clients without app restart");
                await Do(()=>ActivateInstalledPackage(savedPackage!));
                var restored=await Task.WhenAll(ReadMessage(first,"bootstrap.replace",Latest),ReadMessage(second,"bootstrap.replace",Latest));
                Check(restored[0]["ActivePackageId"]?.GetValue<string>()==restored[1]["ActivePackageId"]?.GetValue<string>()&&Geometry(await HttpWindow())==(672,baseline.Left+29),"reactivate saved managed package restores latest saved layout in both browsers");
                using var reconnect=new ClientWebSocket();await reconnect.ConnectAsync(ws,CancellationToken.None);
                var snapshot=await ReadMessage(reconnect,"snapshot");
                Check(snapshot["Generation"]?.GetValue<long>()==restored[0]["Generation"]!.GetValue<long>()&&Geometry(await HttpWindow())==(672,baseline.Left+29),"newly attached browser gets latest generation and retained saved layout");
                reconnect.Abort();
                File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
            }catch(Exception e){File.WriteAllText(Path.Combine(output,"ERROR.txt"),e.ToString());}
            finally{
                resume.TrySetResult();first.Abort();second.Abort();
                await Ui(async()=>{webBootstrapCommitBarrier=null;await StopWebStream();HostWindow?.Close();});
            }
        });
    }
}
