using NeoBPSys.WebStream;
using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;
using System.Diagnostics;

if(args.Contains("--self-test")){await WebSelfTest.RunAsync();return;}
if(args.Length==2&&args[0]=="--layout-test"){await WebSelfTest.RunLayoutTestAsync(args[1]);return;}
var parameters=new Dictionary<string,string>(StringComparer.Ordinal);
for(int i=0;i+1<args.Length;i+=2)parameters[args[i]]=args[i+1];
if(!parameters.TryGetValue("--pipe",out var pipe)||!parameters.TryGetValue("--parent-pid",out var pidString)||!int.TryParse(pidString,out int pid)||
   !parameters.TryGetValue("--parent-start-ticks",out var ticksString)||!long.TryParse(ticksString,out long ticks))
    throw new ArgumentException("This host is launched by the AwAUI main application with a local named pipe and parent identity.");
if(parameters.TryGetValue("--address",out var bind)&&bind!="127.0.0.1")throw new ArgumentException("Loopback-only listener supported.");
var port=parameters.TryGetValue("--port",out var portString)?int.Parse(portString):19527;
using var parent=Process.GetProcessById(pid);if(parent.StartTime.ToUniversalTime().Ticks!=ticks)throw new InvalidOperationException("Parent process identity mismatch.");
using var cancel=new CancellationTokenSource();
_ = Task.Run(async()=>{try{await parent.WaitForExitAsync(cancel.Token);cancel.Cancel();}catch(OperationCanceledException){}});
var state=new WebState();
await using var host=await LocalWebHost.StartAsync(Path.Combine(AppContext.BaseDirectory,"wwwroot"),state,port,cancel.Token);
using var client=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous);
await client.ConnectAsync(10000,cancel.Token);
using var input=new StreamReader(client,new UTF8Encoding(false),false,4096,true);
using var output=new StreamWriter(client,new UTF8Encoding(false),4096,true){AutoFlush=true};
var writes=new SemaphoreSlim(1);
long outbound=0,inbound=0;
async Task Reply(string type,JsonNode? payload){
    await writes.WaitAsync(cancel.Token);
    try{await output.WriteLineAsync(new JsonObject{["protocolVersion"]=8,["sequence"]=++outbound,["type"]=type,["payload"]=payload?.DeepClone()}.ToJsonString().AsMemory(),cancel.Token);}finally{writes.Release();}
}
state.ClientCountChanged+=count=>_ = Reply("sidecar.clientsChanged",new JsonObject{["count"]=count});
state.TransitionAcknowledged+=(type,id)=>_ = Reply(type,new JsonObject{["correlationId"]=id});
await Reply("sidecar.ready",new JsonObject{["port"]=host.Address.Port,["listenAddress"]="127.0.0.1"});
try{
    while(!cancel.IsCancellationRequested){
        var line=await input.ReadLineAsync(cancel.Token);if(line is null)break;
        if(line.Length>64*1024*1024)throw new InvalidDataException("IPC message oversized.");
        if(JsonNode.Parse(line) is not JsonObject envelope||envelope["protocolVersion"]?.GetValue<int>()!=8)continue;
        long sequence=envelope["sequence"]?.GetValue<long>()??0;if(sequence<=inbound)continue;inbound=sequence;
        var type=envelope["type"]?.GetValue<string>()??"";var payload=envelope["payload"] as JsonObject??new();
        try{
            switch(type){
                case "host.hello": await Reply("heartbeat",new JsonObject());break;
                case "bootstrap.replace": state.ReplaceBootstrap(payload);await Reply("bootstrap.applied",new JsonObject{["Generation"]=payload["Generation"]?.DeepClone(),["WindowCount"]=state.Windows()?.Count??0,["RenderableWindowCount"]=state.Windows()?.Count(w=>w?["available"]?.GetValue<bool>()==true)??0,["ActivePackageId"]=payload["ActivePackageId"]?.DeepClone()});break;
                case "localization.replace":state.ReplaceLocalization(payload);await Reply("localization.applied",new JsonObject{["Revision"]=payload["Revision"]?.DeepClone(),["Culture"]=payload["Culture"]?.DeepClone()});break;
                case "runtime.authoritative":state.ReplaceAuthority(payload);break;
                case "runtime.snapshot":state.PublishRuntime(payload);break;
                case "runtime.bindingPatch":state.PublishRuntime(payload,true);break;
                case "behavior.stopAllLoops":case "behavior.event":case "transition.prepare":case "transition.committed":case "transition.cancel":state.BroadcastEvent(type,payload);break;
                case "heartbeat":await Reply("heartbeat",new JsonObject());break;
                case "shutdown":cancel.Cancel();break;
            }
        } catch(InvalidDataException ex){await Reply("error",new JsonObject{["message"]=ex.Message,["type"]=type});}
    }
}catch(OperationCanceledException){}finally{cancel.Cancel();}

