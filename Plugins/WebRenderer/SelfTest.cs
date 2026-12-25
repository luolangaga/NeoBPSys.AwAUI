using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
namespace NeoBPSys.WebStream;
internal static class WebSelfTest
{
    internal static JsonObject FixtureBootstrap()=>JsonNode.Parse("""
    {"ProtocolVersion":8,"SchemaVersion":1,"Generation":1,"ActivePackageId":"fixture",
    "Windows":[{"FullWindowType":"PickWindow","DisplayName":"Pick","Resources":{},"Diagnostics":[],
    "Layout":{"WindowSettings":{"ViewboxStretch":"Fill"},"CanvasSettings":{"CanvasWidth":1280,"CanvasHeight":720},"ControlLayout":{"Controls":{"Title":{"ControlType":"Text","Left":16,"Top":16,"Width":500,"Height":64,"Text":"Fixture","FontSize":48}}}}}],
    "Assets":{},"Localization":{"SchemaVersion":1,"Revision":1,"Culture":"zh-CN","StaticTexts":{},"MapV2Texts":{}}}
    """)!.AsObject();
    public static async Task RunLayoutTestAsync(string resourceRoot){
        var root=Path.GetFullPath(resourceRoot);
        var windows=Directory.EnumerateFiles(Path.Combine(root,"FrontedLayouts"),"*.json").Select(file=>{
            string key=Path.GetFileNameWithoutExtension(file);
            var layout=JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            var behaviorPath=Path.Combine(root,"FrontedBehaviors",key+".behaviors.json");
            var behavior=File.Exists(behaviorPath)?JsonNode.Parse(File.ReadAllText(behaviorPath)) as JsonObject:null;
            return new WebSnapshotBuilder.Window(key,key,layout,behavior);
        }).ToArray();
        var bootstrap=WebSnapshotBuilder.Build(windows,"original",1,reference=>{
            if(!reference.StartsWith("Resources/",StringComparison.OrdinalIgnoreCase))return null;
            var path=Path.Combine(root,"bpui",reference.Split('#')[0][10..]);
            return File.Exists(path)?path:null;
        },root);
        var state=new WebState();
        state.ReplaceBootstrap(bootstrap);
        await using var bridge=new WebStreamClient();
        await bridge.StartAsync(Environment.ProcessPath!,0);
        var applied=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.MessageReceived+=message=>{if(message["type"]?.GetValue<string>()=="bootstrap.applied")applied.TrySetResult(true);};
        await bridge.SendAsync("bootstrap.replace",bootstrap);
        await applied.Task.WaitAsync(TimeSpan.FromSeconds(20));
        using var http=new HttpClient{BaseAddress=bridge.BrowserAddress};
        foreach(var w in windows){
            string id=WebState.EncodeName(w.Type);
            var actual=JsonNode.Parse(await http.GetStringAsync("api/bootstrap/"+id))!;
            var background=actual["Layout"]?["CanvasSettings"]?["BackgroundImage"]?.GetValue<string>();
            if(!string.IsNullOrEmpty(background)){
                var url=actual["Resources"]?[background]?.GetValue<string>()??throw new Exception("Missing actual background "+background);
                using var result=await http.GetAsync(url.TrimStart('/'));
                result.EnsureSuccessStatusCode();
                if((await result.Content.ReadAsByteArrayAsync()).Length<100)throw new Exception("Actual background empty");
            }
            if(!(await http.GetStringAsync("render/"+id)).Contains("web-renderer-client-build-id"))throw new Exception("Bad client page "+w.Type);
            Console.WriteLine("PASS original "+w.Type);
        }
        Console.WriteLine($"PASS {windows.Length}/{windows.Length} original windows, {(bootstrap["Assets"] as JsonObject)?.Count} unique assets");
    }
    public static async Task RunAsync(){
        var count=0;
        void Assert(bool condition,string test){if(!condition)throw new Exception(test);count++;Console.WriteLine("PASS "+test);}
        var state=new WebState();var boot=FixtureBootstrap();state.ReplaceBootstrap(boot);
        var runtime=JsonNode.Parse("""{"SchemaVersion":2,"Generation":1,"Sequence":1,"LocalizationRevision":1,"Values":{"Score":{"Kind":"number","Value":3}}}""")!.AsObject();
        state.PublishRuntime(runtime);
        await using var host=await LocalWebHost.StartAsync(Path.Combine(AppContext.BaseDirectory,"wwwroot"),state,0);
        using var http=new HttpClient {BaseAddress=host.Address};
        Assert((await http.GetStringAsync("health")).Contains("Ready"),"health ready");
        Assert((await http.GetStringAsync("api/windows")).Contains("PickWindow"),"real window list");
        var encoded=WebState.EncodeName("PickWindow");
        Assert((await http.GetStringAsync("api/bootstrap/"+encoded)).Contains("1280"),"bootstrap canvas");
        Assert((await http.GetStringAsync("render/"+encoded)).Contains("web-renderer-client-build-id"),"original client index");
        Assert((await http.GetAsync("render/nope")).StatusCode==HttpStatusCode.NotFound,"unknown window rejected");
        using var ws=new ClientWebSocket();
        await ws.ConnectAsync(new UriBuilder(host.Address){Scheme="ws",Path="/ws"}.Uri,CancellationToken.None);
        async Task<JsonObject> Read(){var buf=new byte[65536];using var stream=new MemoryStream();WebSocketReceiveResult r;do{r=await ws.ReceiveAsync(buf,CancellationToken.None);stream.Write(buf,0,r.Count);}while(!r.EndOfMessage);return JsonNode.Parse(stream.ToArray())!.AsObject();}
        Assert((await Read())["type"]!.GetValue<string>()=="serverStatus","WS status");
        Assert((await Read())["type"]!.GetValue<string>()=="bootstrap.replace","WS bootstrap");
        Assert((await Read())["type"]!.GetValue<string>()=="localization.replace","WS localization");
        Assert((await Read())["payload"]!["Values"]!["Score"]!["Value"]!.GetValue<int>()==3,"WS real snapshot");
        state.PublishRuntime(JsonNode.Parse("""{"SchemaVersion":2,"Generation":1,"Sequence":2,"LocalizationRevision":1,"Values":{"Score":{"Kind":"number","Value":7}}}""")!.AsObject(),true);
        var patch=await Read();
        Assert(patch["type"]!.GetValue<string>()=="bindingPatch"&&patch["payload"]!["Values"]!["Score"]!["Value"]!.GetValue<int>()==7,"live binding update");
        bool stale=false;try{state.PublishRuntime(runtime);}catch(InvalidDataException){stale=true;}Assert(stale,"stale runtime rejected");
        using var bad=new ClientWebSocket();bad.Options.SetRequestHeader("Origin","https://bad.example");
        bool blocked=false;try{await bad.ConnectAsync(new UriBuilder(host.Address){Scheme="ws",Path="/ws"}.Uri,CancellationToken.None);}catch(WebSocketException){blocked=true;}Assert(blocked,"cross-origin WebSocket denied");
        ws.Abort();
        await using var bridge=new WebStreamClient();
        await bridge.StartAsync(Environment.ProcessPath!,0);
        var applied=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.MessageReceived+=message=>{if(message["type"]?.GetValue<string>()=="bootstrap.applied")applied.TrySetResult(true);};
        await bridge.SendAsync("bootstrap.replace",boot);
        Assert(await applied.Task.WaitAsync(TimeSpan.FromSeconds(10)),"real child process IPC bootstrap acknowledged");
        Assert(bridge.IsRunning&&bridge.BrowserAddress is not null,"real child process ready");
        using var bridgeHttp=new HttpClient{BaseAddress=bridge.BrowserAddress};
        Assert((await bridgeHttp.GetStringAsync("api/windows")).Contains("PickWindow"),"real child process HTTP");
        await bridge.SendAsync("runtime.snapshot",runtime);
        var countSignal=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transitionSignal=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.MessageReceived+=message=>{if(message["type"]?.GetValue<string>()=="sidecar.clientsChanged"&&message["payload"]?["count"]?.GetValue<int>()==1)countSignal.TrySetResult(true);if(message["type"]?.GetValue<string>()=="transition.exitCompleted"&&message["payload"]?["correlationId"]?.GetValue<string>()=="fixture-transition")transitionSignal.TrySetResult(true);};
        using var bridgeSocket=new ClientWebSocket();
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await bridgeSocket.ConnectAsync(new UriBuilder(bridge.BrowserAddress!){Scheme="ws",Path="/ws"}.Uri,deadline.Token);
        bool live=false;
        for(int i=0;i<6&&!live;i++){
            var bytes=new byte[65536];using var body=new MemoryStream();WebSocketReceiveResult message;
            do{message=await bridgeSocket.ReceiveAsync(bytes,deadline.Token);body.Write(bytes,0,message.Count);}while(!message.EndOfMessage);
            var parsed=JsonNode.Parse(body.ToArray())!;
            if(parsed["type"]?.GetValue<string>()=="snapshot")live=parsed["payload"]?["Values"]?["Score"]?["Value"]?.GetValue<int>()==3;
        }
        Assert(live,"actual executable IPC-to-WebSocket snapshot");
        Assert(await countSignal.Task.WaitAsync(TimeSpan.FromSeconds(10)),"actual WebSocket client count IPC");
        await bridge.SendAsync("transition.prepare",new JsonObject{["correlationId"]="fixture-transition",["requests"]=new JsonArray()});
        var buffer=new byte[65536];using(var body=new MemoryStream()){
            WebSocketReceiveResult received;
            do{received=await bridgeSocket.ReceiveAsync(buffer,deadline.Token);body.Write(buffer,0,received.Count);}while(!received.EndOfMessage);
            var command=JsonNode.Parse(body.ToArray())!;
            Assert(command["type"]?.GetValue<string>()=="transition.prepare","transition command reaches WebSocket");
        }
        await bridgeSocket.SendAsync(Encoding.UTF8.GetBytes("""{"type":"transition.exitCompleted","correlationId":"fixture-transition"}"""),WebSocketMessageType.Text,true,deadline.Token);
        Assert(await transitionSignal.Task.WaitAsync(TimeSpan.FromSeconds(10)),"browser transition acknowledgement IPC");
        bridgeSocket.Abort();
        var reconnectState=new WebState();reconnectState.ReplaceBootstrap(boot);
        JsonObject Runtime(int value,int seq)=>new(){["SchemaVersion"]=2,["Generation"]=1,["Sequence"]=seq,["LocalizationRevision"]=1,["Values"]=new JsonObject{["Pick"]=new JsonObject{["Kind"]="number",["Value"]=value}}};
        reconnectState.PublishRuntime(Runtime(0,1));
        var existing=reconnectState.Attach(19527,"fixture");
        existing.Reader.TryRead(out _);existing.Reader.TryRead(out _);existing.Reader.TryRead(out _);existing.Reader.TryRead(out _);
        reconnectState.ReplaceAuthority(Runtime(2,1));
        var reconnected=reconnectState.Attach(19527,"fixture");
        reconnected.Reader.TryRead(out _);reconnected.Reader.TryRead(out _);reconnected.Reader.TryRead(out _);
        Assert(reconnected.Reader.TryRead(out var newInitial)&&JsonNode.Parse(newInitial!)?["payload"]?["Values"]?["Pick"]?["Value"]?.GetValue<int>()==2,"reconnect uses authority during retained old presentation");
        reconnectState.PublishRuntime(Runtime(1,2),true);
        Assert(existing.Reader.TryRead(out var oldLive)&&JsonNode.Parse(oldLive!)?["payload"]?["Values"]?["Pick"]?["Value"]?.GetValue<int>()==1,"existing client sees intermediate retained target");
        Assert(reconnected.Reader.TryRead(out var filtered)&&JsonNode.Parse(filtered!)?["payload"]?["Values"]?["Pick"] is null,"reconnected client cannot regress to intermediate pick");
        reconnectState.PublishRuntime(Runtime(2,3),true);
        Assert(reconnected.Reader.TryRead(out var caughtUp)&&JsonNode.Parse(caughtUp!)?["payload"]?["Values"]?["Pick"]?["Value"]?.GetValue<int>()==2,"reconnect catch-up accepts latest shared presentation");
        reconnectState.PublishRuntime(Runtime(3,4),true);
        Assert(reconnected.Reader.TryRead(out var renewed)&&JsonNode.Parse(renewed!)?["payload"]?["Values"]?["Pick"]?["Value"]?.GetValue<int>()==3,"caught-up browser resumes regular live updates");
        Console.WriteLine($"PASS {count}/{count}");
    }
}

