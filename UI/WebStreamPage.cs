using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using NeoBPSys.WebStream;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Services;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    WebStreamClient? webStream;
    readonly State<string> webStatus=new("未启动"), webPort=new("19527");
    readonly State<bool> webBusy=new(false);
    readonly State<int> webUiRevision=new(0);
    bool webStopping;
    CancellationTokenSource? webStartCancellation;
    readonly List<(string Id,FrontedLayout Layout)> webLayouts=[];
    readonly List<JsonObject> webBehaviors=[];
    HashSet<string> webSubscribedEvents=new(StringComparer.Ordinal);
    bool HasWebBehaviorSubscriber(string eventType)=>webStream?.IsRunning==true&&Volatile.Read(ref webClientCount)>0&&Volatile.Read(ref webSubscribedEvents).Contains(eventType);
    static HashSet<string> CollectWebBehaviorSubscriptions(IEnumerable<JsonObject> docs){var result=new HashSet<string>(StringComparer.Ordinal);void Add(JsonNode? trigger){if(trigger is JsonObject value&&value["EventType"] is JsonValue field&&field.TryGetValue<string>(out var name)&&!string.IsNullOrEmpty(name))result.Add(name);}foreach(var doc in docs)if(doc["ControlBehaviorSets"] is JsonArray sets)foreach(var set in sets)if(set?["Behaviors"] is JsonArray list)foreach(var b in list){if(b is not JsonObject behavior||(behavior["Enabled"] is JsonValue enabled&&enabled.TryGetValue<bool>(out var active)&&!active))continue;switch(behavior["Kind"] is JsonValue kind&&kind.TryGetValue<string>(out var kindText)?kindText:null){case "Loop":Add(behavior["StartTrigger"]);if(behavior["StopTriggers"] is JsonArray stops)foreach(var stop in stops)Add(stop);break;case "Transition":Add(behavior["TransitionTrigger"]);break;case "OneShot":Add(behavior["Trigger"]);break;}}return result;}
    int webClientCount;
    readonly Dictionary<string,(long Stamp,long Length,JsonObject Asset)> webImageCache=new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim webSend=new(1);
    long webGeneration,webSequence,webLayoutRevision;
    string webMode="";
    JsonObject? webLastValues,webLastAuthority;
    bool webQueued;
    Func<Task>? webBootstrapCommitBarrier; // used only by the explicitly isolated layout reload acceptance fixture
    Node WebStreamingCard()
    {
        if(!extensionWebRenderer.Value)return Card("Web Renderer", Tx("扩展已关闭"), Btn("管理扩展",()=>Go("extensions"))); _=webUiRevision.Value;
        bool busy=webBusy.Value;
        var active=webStream is {IsRunning:true};
        var controls=new List<Node>{Tx("使用原版网页渲染器，地址仅在本机开放，可作为 OBS 浏览器源。","subtitle"),
            Row(Field(webPort.Value,t=>webPort.Value=t,"width:120px;"),TourTarget(Btn(busy?"处理中…":active?"已启动":"启动",()=>_ = StartWebStream()),"ModuleWebStart"),
            TourTarget(Btn("停止",()=>_ = StopWebStream()),"ModuleWebStop"),Btn("打开网页",()=>{if(webStream?.BrowserAddress is {} url)_=Platform.Launcher.LaunchUriAsync(url);})),
            TourTarget(Tx(webStatus.Value,"subtitle"),"ModuleWebStatus")};
        if(webStream?.BrowserAddress is {} address)
            controls.Add(Box("column",webLayouts.ToArray().Select(w=>Row(Tx(w.Layout.DisplayName()),TourTarget(Btn("打开",()=>{if(webStream?.BrowserAddress is {} current&&webLayouts.Any(x=>x.Id==w.Id))_=Platform.Launcher.LaunchUriAsync(new Uri(current,"render/"+EncodeWebWindow(w.Id)));}),"ModuleWebRoute"+w.Id))).ToArray()));
        return Card("Web Renderer 网页直播源",controls.ToArray());
    }
    static string EncodeWebWindow(string id)=>Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(id)).TrimEnd('=').Replace('+','-').Replace('/','_');
    string WebHostPath()
    {
        var exeName=OperatingSystem.IsWindows()?"NeoBPSys.WebStream.exe":"NeoBPSys.WebStream";
        foreach(var folder in new[]{Path.Combine(AppContext.BaseDirectory,"WebRenderer"),Path.Combine(AppContext.BaseDirectory,"Plugins","WebRenderer"),AppContext.BaseDirectory})
            if(File.Exists(Path.Combine(folder,exeName)))return Path.Combine(folder,exeName);
        for(var d=new DirectoryInfo(AppContext.BaseDirectory);d is not null;d=d.Parent)
        {
            var candidate=Path.Combine(d.FullName,"Plugins","WebRenderer","artifacts","publish",exeName);
            if(File.Exists(candidate))return candidate;
        }
        throw new FileNotFoundException("WebRenderer 尚未打包");
    }
    async Task StartWebStream()
    {
        if(OriginalTourActive){Report("教程不会开启真实网页直播");return;}
        if(!extensionWebRenderer.Peek()||webBusy.Value||webStopping||webStream?.IsRunning==true)return;
        if(!int.TryParse(webPort.Value,out var port)||port is <1 or >65535){webStatus.Value="端口须为 1–65535";return;}
        webBusy.Value=true;webUiRevision.Value++;
        using var startToken=new CancellationTokenSource();
        webStartCancellation=startToken;
        try
        {
            var stream=new WebStreamClient();
            webStream=stream;
            webClientCount=0;stream.MessageReceived+=message=>{if(message["type"]?.GetValue<string>()=="sidecar.clientsChanged"){int next=message["payload"]?["count"]?.GetValue<int>()??0;int previous=Interlocked.Exchange(ref webClientCount,next);if(next>previous)Root?.Host?.Dispatcher?.Post(()=>_ = ReplayWebState());}};
            await stream.StartAsync(WebHostPath(),port,startToken.Token);
            startToken.Token.ThrowIfCancellationRequested();
            await PublishWebSnapshot(true);
            startToken.Token.ThrowIfCancellationRequested();
            frontChanged+=OnWebFrontChanged;
            webStatus.Value=stream.BrowserAddress?.ToString()??"已启动";
            Refresh();
        }
        catch(OperationCanceledException)when(startToken.IsCancellationRequested){await StopWebStreamCore();webStatus.Value="已停止";}
        catch(Exception ex){await StopWebStreamCore();webStatus.Value="启动失败："+ex.Message;}
        finally{webStartCancellation=null;webBusy.Value=false;webUiRevision.Value++;}
    }
    async Task StopWebStream()
    {
        if(webStartCancellation is {} pending){pending.Cancel();return;}
        if(webStopping)return;
        webStopping=true;webBusy.Value=true;webUiRevision.Value++;
        try{await StopWebStreamCore();webStatus.Value="已停止";}
        catch(Exception ex){webStatus.Value="停止失败："+ex.Message;}
        finally{webStopping=false;webBusy.Value=false;webUiRevision.Value++;}
    }
    async Task StopWebStreamCore()
    {
        frontChanged-=OnWebFrontChanged;
        var stream=webStream;webStream=null;
        if(stream is not null){await webSend.WaitAsync();try{await stream.DisposeAsync();}finally{webSend.Release();}}
        webLayouts.Clear();webBehaviors.Clear();Volatile.Write(ref webSubscribedEvents,new HashSet<string>(StringComparer.Ordinal));webImageCache.Clear();webLastValues=null;webLastAuthority=null;webMode="";
        Interlocked.Exchange(ref webClientCount,0);
        webUiRevision.Value++;
    }
    void InvalidateWebLayout(){cachedActiveWindows=null;Interlocked.Increment(ref webLayoutRevision);OnWebFrontChanged();}
    string CurrentWebLayoutMode()=>$"{packageDir.Value}|{isBo3.Value}|{locale.Value}|{Interlocked.Read(ref webLayoutRevision)}";
    void OnWebFrontChanged()
    {
        if(webStream?.IsRunning!=true||webQueued)return;
        webQueued=true;
        Root?.Host?.Dispatcher?.Post(async ()=>{webQueued=false;try{await PublishWebSnapshot(false);}catch(Exception ex){webStatus.Value="同步失败："+ex.Message;}});
    }
    async Task PublishWebSnapshot(bool force)
    {
        var stream=webStream;if(stream?.IsRunning!=true)return;
        await webSend.WaitAsync();
        try
        {
            if(webStream!=stream)return;
            string mode=CurrentWebLayoutMode();
            if(force||mode!=webMode)
            {
                var package=string.IsNullOrWhiteSpace(packageDir.Value)?null:FrontedPackage.LoadDirectory(packageDir.Value);
                var resolver=package is null?new FrontedResourceResolver(ResourceRoot):package.CreateResourceResolver(ResourceRoot);
                var specs=new List<WebSnapshotBuilder.Window>();var nextLayouts=new List<(string Id,FrontedLayout Layout)>();var nextBehaviors=new List<JsonObject>();webImageCache.Clear();
                var keys=WindowTypes.Select(w=>w.Key).Concat(package?.Windows.Select(w=>w.Window)??Array.Empty<string>()).Distinct(StringComparer.Ordinal);
                foreach(var key in keys)
                {
                                        var effectivePackage=EffectivePackageForKey(key,package);
                    var layout=LoadEditedLayout(key,effectivePackage);
                    nextLayouts.Add((key,layout));
                    var raw=JsonNode.Parse(layout.Raw.GetRawText())!.AsObject();
                    // Explicit BO3 projection makes the browser match the native effective layout.
                    if(isBo3.Value&&layout.EffectiveLayout.ValueKind==JsonValueKind.Object)
                    {
                        raw["ControlLayout"]=JsonNode.Parse(layout.EffectiveLayout.GetRawText());
                        raw["CanvasSettings"]!["BackgroundImage"]=layout.BackgroundImage;
                        raw["CanvasSettings"]!["EnableBoModeStates"]=false;
                    }
                    JsonObject? behavior=null;
                    var behaviorFile=EditedBehaviorPath(key,effectivePackage);
                    if(key.IndexOfAny(Path.GetInvalidFileNameChars())<0&&File.Exists(behaviorFile))behavior=JsonNode.Parse(File.ReadAllText(behaviorFile)) as JsonObject;
                    if(behavior is not null)nextBehaviors.Add(behavior);
                    specs.Add(new(key,layout.DisplayName(locale.Value.Replace('-','_')),raw,behavior));
                }
                var roots=package is null?new[]{AssetRoot}:new[]{AssetRoot,package.Root};
                var boot=WebSnapshotBuilder.Build(specs,package?.PackageId??"builtin",++webGeneration,reference=>ResolveWebResource(reference,resolver),ResourceRoot,locale.Value,roots);
                await SendWebBootstrapAsync(stream,boot);
                if(NeoApplication.CaptureTest&&webBootstrapCommitBarrier is {} proofGate){webBootstrapCommitBarrier=null;await proofGate();}
                if(webStream!=stream)return;
                webLayouts.Clear();webLayouts.AddRange(nextLayouts);webBehaviors.Clear();webBehaviors.AddRange(nextBehaviors);Volatile.Write(ref webSubscribedEvents,CollectWebBehaviorSubscriptions(nextBehaviors));
                webSequence=0;webLastValues=null;webLastAuthority=null;webMode=mode;webUiRevision.Value++;
            }
            // A save may have completed while the previous bootstrap was awaiting its ACK. Never send current state into a stale layout.
            if(CurrentWebLayoutMode()!=mode){OnWebFrontChanged();return;}
            var values=new JsonObject{["IsBo3Mode"]=ResolvedWebValue("boolean",JsonValue.Create(isBo3.Value))};
            foreach(var (key,layout) in webLayouts)
            foreach(var control in layout.Controls)
            {
                foreach(var path in FindWebBindings(control.Raw))
                    if(!values.ContainsKey(path))values[path]=WebValue(Bindings.ResolveNative(path));
                var id="control:"+key+":"+control.Name;
                var raw=control.Raw;
                switch(control.Type)
                {
                    case "LocalizedText": values[id]=ResolvedWebValue("localizedControl",new JsonObject{["ControlId"]=id,["DisplayText"]=FrontedText.Resolve(raw,Bindings)});break;
                    case "MapNameText": values[id]=ResolvedWebValue("mapName",new JsonObject{["ControlId"]=id,["DisplayText"]=Bindings.GetMapNameText(raw)});break;
                    case "GameProgressText":
                        var text=Bindings.GetGameProgressText(raw);int progress=(int)game.GameProgress;bool overtime=progress>=10||(isBo3.Value&&progress>=6);int number=overtime?(isBo3.Value?3:5):progress/2+1;bool first=progress%2==0;bool cjk=locale.Value!="en-US";string gameText=progress<0?text:(cjk?$"第{number}局"+(overtime?"加赛":""):$"Game {number}"+(overtime?" OT":""));string halfText=progress<0?"":cjk?(first?"上半场":"下半场"):(first?"First half":"Second half");
                        values[id]=ResolvedWebValue("gameProgressDisplay",new JsonObject{["IsValid"]=true,["IsFree"]=(int)game.GameProgress<0,["FullText"]=text,["GameText"]=gameText,["HalfText"]=halfText,["GameNumber"]=number,["IsOvertime"]=overtime,["Half"]=first?"FirstHalf":"SecondHalf",["IsCjkCulture"]=cjk});break;
                    case "GlobalScoreRow":
                        var scoreCells=new JsonObject();
                        string team=raw.Str("TeamType")??"HomeTeam";
                        foreach(var cell in raw.Items("Cells"))if(cell.Str("Id") is {} cellId&&Bindings.ResolveScore(team,cellId) is {} scoreCell)
                            scoreCells[cellId]=new JsonObject{["Text"]=scoreCell.Text,["Camp"]=scoreCell.Camp};
                        values[id]=ResolvedWebValue("globalScoreRow",new JsonObject{["Cells"]=scoreCells});break;
                    case "TalentTraitDisplay":
                        var talents=new JsonArray();
                        foreach(var image in Bindings.ResolveTalent(raw.Str("DisplayKind")??"",(int)raw.Num("PlayerIndex",0)))
                            if(WebAsset(image) is {} talentAsset)talents.Add((JsonNode)talentAsset);
                        values[id]=ResolvedWebValue("talentTraitDisplay",new JsonObject{["Assets"]=talents});break;
                    case "MapV2Display":
                        var mapKey=raw.Str("MapKey")??"";
                        if(Bindings.ResolveMap(mapKey) is {} map)
                            values[id]=ResolvedWebValue("mapV2Display",new JsonObject{["MapKey"]=mapKey,["MapDisplayName"]=map.MapName,["CampDisplayName"]=map.CampName??"",["TeamName"]=map.TeamName??"",["MapImage"]=WebAsset(map.Image),["IsBanned"]=map.IsBanned,["IsPicked"]=map.IsPicking,["IsCampVisible"]=!string.IsNullOrEmpty(map.CampName),["CampKey"]=map.CampName});
                        break;
                }
            }
            // Cache a second snapshot only for new/reconnecting browser sources. It must not
            // overwrite the live retained snapshot of already connected viewers or native windows.
            var authority=(JsonObject)values.DeepClone();
            foreach(var pair in values)
            {
                if(characterTransitions.TryGetPresentation(pair.Key,out _,out _))
                    authority[pair.Key]=WebValue(Bindings.ResolveAuthoritative(pair.Key));
            }
            if(webLastAuthority is null||!JsonNode.DeepEquals(webLastAuthority,authority))
            {
                await stream.SendAsync("runtime.authoritative",new JsonObject{["SchemaVersion"]=2,["Generation"]=webGeneration,["Sequence"]=webSequence,["LocalizationRevision"]=webGeneration,["Values"]=authority.DeepClone()});
                webLastAuthority=authority;
            }
            bool full=webLastValues is null;var changed=full?values:new JsonObject();
            if(!full)foreach(var pair in values)if(!JsonNode.DeepEquals(webLastValues![pair.Key],pair.Value))changed[pair.Key]=pair.Value?.DeepClone();
            if(full||changed.Count>0)
            {
                await stream.SendAsync(full?"runtime.snapshot":"runtime.bindingPatch",new JsonObject{["SchemaVersion"]=2,["Generation"]=webGeneration,["Sequence"]=++webSequence,["LocalizationRevision"]=webGeneration,["Values"]=changed.DeepClone()});
                webLastValues=values;
            }
        }
        finally{webSend.Release();}
    }
    async Task ReplayWebState()
    {
        if(webStream?.IsRunning!=true)return;
        foreach(var pair in game.MapV2Dictionary)
        {
            var map=pair.Value;
            await WebBehaviorEventAsync("MapV2.PickingBorderStateChanged",new JsonObject{["MapKey"]=pair.Key,["IsMapV2Breathing"]=map.IsBreathing,["IsMapBanned"]=map.IsBanned,["IsPickingBorderVisible"]=map.IsBreathing&&!map.IsBanned},source:"WebRendererStateReplay");
        }
        var current=guidance.GetRuntimeSnapshot();
        if(current.IsStarted&&current.CurrentAction is {} action)
            await WebBehaviorEventAsync("Guidance.StepChanged",new JsonObject{["StepIndex"]=current.CurrentStepIndex,["Action"]=action.ToString(),["Indexes"]=new JsonArray(current.CurrentIndexes.Select(i=>(JsonNode?)i).ToArray()),["Index"]=current.CurrentIndexes.Count>0?JsonValue.Create(current.CurrentIndexes[0]):null,["Time"]=JsonValue.Create(current.CurrentTime)},source:"WebRendererStateReplay");
    }
    static JsonNode? BehaviorValue(object? value,int depth=0)
    {
        if(depth>8)return null;
        return value switch
        {
            null=>null,JsonNode n=>n.DeepClone(),string text=>JsonValue.Create(text),bool b=>JsonValue.Create(b),
            int i=>JsonValue.Create(i),long i=>JsonValue.Create(i),float f when float.IsFinite(f)=>JsonValue.Create(f),
            double d when double.IsFinite(d)=>JsonValue.Create(d),Enum e=>JsonValue.Create(e.ToString()),
            IReadOnlyDictionary<string,object?> map=>new JsonObject(map.Take(128).Select(x=>new KeyValuePair<string,JsonNode?>(x.Key,BehaviorValue(x.Value,depth+1)))),
            System.Collections.IEnumerable values=>new JsonArray(values.Cast<object?>().Take(128).Select(x=>BehaviorValue(x,depth+1)).ToArray()),
            _=>null
        };
    }
    string? ResolveActiveCharacterBehaviorGuid(string name)
    {
        var package=string.IsNullOrWhiteSpace(packageDir.Value)?null:FrontedPackage.LoadDirectory(packageDir.Value);
        if(package is not null&&!package.Windows.Any(w=>w.Window=="BpWindow"))return null;
        return LoadEditedLayout("BpWindow",package).Controls.FirstOrDefault(c=>c.Name==name)?.Raw.Str("BehaviorGuid");
    }
    Task OnWebOwnerAsync(Func<Task> action)
    {
        if(Root?.Host?.Dispatcher is not {} dispatcher)return Task.CompletedTask;
        var tcs=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(async ()=>{try{await action();tcs.TrySetResult();}catch(Exception ex){tcs.TrySetException(ex);}});
        return tcs.Task;
    }
    // Unified transaction: the authoritative service has already committed exactly once.
    // Native and web Exit graphs finish first, retained presentation changes once, then both Enter graphs.
    async Task RunQueuedCharacterTransitionAsync(IReadOnlyList<PortableCharacterTransitionRequest> requests,Func<Task> apply,CancellationToken ct)
    {
        using var native=FrontedBehaviorRuntime.BeginControlledTransition(requests.Select(r=>new FrontedBehaviorRuntime.ControlledTransitionRequest(r.TransitionType,r.TargetBehaviorGuid,r.TargetDisplayName,r.Payload)),ct);
        var stream=webStream;var generation=webGeneration;
        var wire=new JsonArray(requests.Where(r=>!string.IsNullOrWhiteSpace(r.TargetBehaviorGuid)).Select(r=>(JsonNode)new JsonObject{
            ["WindowType"]=r.WindowType,["TransitionType"]=r.TransitionType,["TargetBehaviorGuid"]=r.TargetBehaviorGuid,
            ["TargetDisplayName"]=r.TargetDisplayName,["Payload"]=BehaviorValue(r.Payload)}).ToArray());
        bool web=stream?.IsRunning==true&&Volatile.Read(ref webClientCount)>0&&wire.Count>0;
        if(native.MatchedTargetCount==0&&!web){await apply();return;}
        string id=Guid.NewGuid().ToString("N");
        var exit=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enter=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Received(JsonObject response)
        {
            if(response["payload"]?["correlationId"]?.GetValue<string>()!=id)return;
            switch(response["type"]?.GetValue<string>()){case "transition.exitCompleted":exit.TrySetResult();break;case "transition.enterCompleted":enter.TrySetResult();break;}
        }
        async Task WaitAck(Task ack)
        {
            try{await ack.WaitAsync(TimeSpan.FromMilliseconds(1500),ct);}
            catch(TimeoutException){} // fail-open when browser closes, never duplicate authority.
        }
        async Task ExitWeb()
        {
            if(!web||stream is null)return;
            try{await stream.SendAsync("transition.prepare",new JsonObject{["correlationId"]=id,["generation"]=generation,["requests"]=wire},ct);await WaitAck(exit.Task);}
            catch(Exception ex)when(ex is IOException or InvalidOperationException or ObjectDisposedException){web=false;}
        }
        async Task EnterWeb()
        {
            if(!web||stream is null||stream!=webStream||generation!=webGeneration)return;
            try{
                await stream.SendAsync("transition.committed",new JsonObject{["correlationId"]=id,["requiredGeneration"]=webGeneration,["requiredSequence"]=webSequence},ct);
                await WaitAck(enter.Task);
            }catch(Exception ex)when(ex is IOException or InvalidOperationException or ObjectDisposedException){web=false;}
        }
        if(web&&stream is not null)stream.MessageReceived+=Received;
        try
        {
            await Task.WhenAll(native.ExitAsync(),ExitWeb());
            ct.ThrowIfCancellationRequested();
            await apply();
            ct.ThrowIfCancellationRequested();
            // The midpoint callback triggers native invalidation. Publish one consistent web snapshot
            // using the same retained bindings before signaling browser Enter.
            if(web)await OnWebOwnerAsync(()=>PublishWebSnapshot(false));
            ct.ThrowIfCancellationRequested();
            await Task.WhenAll(native.EnterAsync(),EnterWeb());
        }
        finally
        {
            if(stream is not null)stream.MessageReceived-=Received;
            if((ct.IsCancellationRequested||!web)&&stream?.IsRunning==true)
                try{await stream.SendAsync("transition.cancel",new JsonObject{["correlationId"]=id});}catch{}
        }
    }
    async Task WebDispatchNativeBehaviorAsync(string eventType,IReadOnlyDictionary<string,object?> payload,string? source=null)
    {
        if(webStream?.IsRunning!=true)return;
        var data=(JsonObject)BehaviorValue(payload)!;
        var stream=webStream;var requests=new JsonArray();
        foreach(var document in webBehaviors)
            if(document["ControlBehaviorSets"] is JsonArray sets)foreach(var set in sets)
                if(set is JsonObject obj&&obj["Behaviors"] is JsonArray behaviors&&behaviors.Any(b=>b?["Kind"]?.GetValue<string>()=="Transition"&&b?["TransitionTrigger"]?["EventType"]?.GetValue<string>()==eventType))
                    requests.Add((JsonNode)new JsonObject{["TargetBehaviorGuid"]=obj["BehaviorGuid"]?.DeepClone(),["TransitionType"]=eventType,["Payload"]=data.DeepClone()});
        await WebBehaviorEventAsync(eventType,data,source:source);
        if(requests.Count==0||Volatile.Read(ref webClientCount)==0||stream!=webStream)return;
        string id=Guid.NewGuid().ToString("N");
        var exit=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Received(JsonObject response){if(response["type"]?.GetValue<string>()=="transition.exitCompleted"&&response["payload"]?["correlationId"]?.GetValue<string>()==id)exit.TrySetResult(true);}
        stream.MessageReceived+=Received;
        try{
            await webSend.WaitAsync();
            try{
                await stream.SendAsync("transition.prepare",new JsonObject{["correlationId"]=id,["generation"]=webGeneration,["requests"]=requests});
                try{await exit.Task.WaitAsync(TimeSpan.FromMilliseconds(850));}catch(TimeoutException){}
            }finally{webSend.Release();}
            await PublishWebSnapshot(false);
            await stream.SendAsync("transition.committed",new JsonObject{["correlationId"]=id,["requiredGeneration"]=webGeneration,["requiredSequence"]=webSequence});
        }catch(Exception ex){webStatus.Value="转场同步失败："+ex.Message;try{await stream.SendAsync("transition.cancel",new JsonObject{["correlationId"]=id});}catch{}}
        finally{stream.MessageReceived-=Received;}
    }
    static async Task SendWebBootstrapAsync(WebStreamClient stream,JsonObject boot)
    {
        var ack=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handle(JsonObject message)
        {
            if(message["type"]?.GetValue<string>()=="bootstrap.applied")ack.TrySetResult(true);
            else if(message["type"]?.GetValue<string>()=="error"&&message["payload"]?["type"]?.GetValue<string>()=="bootstrap.replace")
                ack.TrySetException(new InvalidDataException(message["payload"]?["message"]?.GetValue<string>()??"Bootstrap rejected"));
        }
        stream.MessageReceived+=Handle;
        try{await stream.SendAsync("bootstrap.replace",boot);await ack.Task.WaitAsync(TimeSpan.FromSeconds(10));}
        finally{stream.MessageReceived-=Handle;}
    }
    async Task WebStopAllLoopsAsync()
    {
        var stream=webStream;
        if(stream?.IsRunning!=true)return;
        try{await stream.SendAsync("behavior.stopAllLoops",new JsonObject());}
        catch(Exception ex){webStatus.Value="停止网页动效失败："+ex.Message;}
    }
    async Task WebBehaviorEventAsync(string eventType,JsonObject payload,string? windowType=null,string? source="AwAUI")
    {
        var stream=webStream;
        if(stream?.IsRunning!=true)return;
        await webSend.WaitAsync();
        try{
            if(webStream!=stream)return;
            await stream.SendAsync("behavior.event",new JsonObject{
                ["SchemaVersion"]=1,["EventType"]=eventType,["WindowType"]=windowType,["CanvasName"]="BaseCanvas",
                ["Timestamp"]=DateTimeOffset.UtcNow.ToString("O"),["Source"]=source,["IsPreview"]=false,
                ["Payload"]=payload.DeepClone(),["Diagnostics"]=new JsonArray()
            });
        }catch(Exception ex){webStatus.Value="行为同步失败："+ex.Message;}
        finally{webSend.Release();}
    }
    static string? ResolveWebResource(string reference,FrontedResourceResolver resolver)
    {
        var plain=reference.Split('#')[0];
        if(plain.StartsWith("pack://application:,,,/Assets/Fonts/",StringComparison.OrdinalIgnoreCase))
        {
            var family=reference.Split('#').Last();
            var path=Directory.Exists(Path.Combine(AssetRoot,"Fonts"))?Directory.EnumerateFiles(Path.Combine(AssetRoot,"Fonts")).FirstOrDefault(x=>Path.GetFileNameWithoutExtension(x).Replace(" ","").Contains(family.Replace(" ",""),StringComparison.OrdinalIgnoreCase)):null;
            return path;
        }
        return resolver.Resolve(plain);
    }
    static IEnumerable<string> FindWebBindings(JsonElement item)
    {
        if(item.ValueKind==JsonValueKind.Object)foreach(var p in item.EnumerateObject()){
            if((p.Name.EndsWith("BindingPath",StringComparison.Ordinal)||p.Name=="Path")&&p.Value.ValueKind==JsonValueKind.String&&p.Value.GetString() is {Length:>0} path)yield return path;
            else foreach(var nested in FindWebBindings(p.Value))yield return nested;
        } else if(item.ValueKind==JsonValueKind.Array)foreach(var node in item.EnumerateArray())foreach(var nested in FindWebBindings(node))yield return nested;
    }
    static JsonObject ResolvedWebValue(string kind,JsonNode? value)=>new(){["Kind"]=kind,["State"]=value is null?"null":"resolved",["Value"]=value};
    JsonObject WebValue(object? value)
    {
        if(value is FrontedImage image){var asset=WebAsset(image);return asset is null?ResolvedWebValue("null",null):new JsonObject{["Kind"]="asset",["State"]="resolved",["Asset"]=asset};}
        return value switch{null=>ResolvedWebValue("null",null),string s=>ResolvedWebValue("string",JsonValue.Create(s)),bool b=>ResolvedWebValue("boolean",JsonValue.Create(b)),int i=>ResolvedWebValue("number",JsonValue.Create(i)),long i=>ResolvedWebValue("number",JsonValue.Create(i)),float f when float.IsFinite(f)=>ResolvedWebValue("number",JsonValue.Create(f)),double d when double.IsFinite(d)=>ResolvedWebValue("number",JsonValue.Create(d)),Enum e=>ResolvedWebValue("enum",JsonValue.Create(e.ToString())),_=>ResolvedWebValue("null",null)};
    }
    JsonObject? WebAsset(FrontedImage? image)
    {
        if(image is null||string.IsNullOrWhiteSpace(image.FilePath))return null;
        if(image.Grayscale||!string.IsNullOrWhiteSpace(image.OverlayPath))
        {
            var item=WebAsset(new FrontedImage(image.FilePath));
            if(item is null)return null;
            item["Grayscale"]=image.Grayscale;
            if(!string.IsNullOrWhiteSpace(image.OverlayPath)&&WebAsset(new FrontedImage(image.OverlayPath)) is {} overlay)
            {
                item["OverlayUrl"]=overlay["Url"]?.DeepClone();
                item["Revision"]=item["Revision"]!.GetValue<string>()+":"+overlay["Revision"]!.GetValue<string>();
            }
            return item;
        }
        try{
            var path=Path.GetFullPath(image.FilePath);
            var roots=new[]{ResourceRoot,AssetRoot,AppConstants.AppDataPath,AppConstants.AppOutputPath,packageDir.Value}.Where(x=>!string.IsNullOrEmpty(x)).Select(x=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(x))+Path.DirectorySeparatorChar);
            if(!roots.Any(x=>path.StartsWith(x,StringComparison.OrdinalIgnoreCase))||!File.Exists(path))return null;
            var info=new FileInfo(path);if(info.Length<=0||info.Length>8*1024*1024||(info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            for(var dir=info.Directory;dir is not null;dir=dir.Parent)if((dir.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            long stamp=info.LastWriteTimeUtc.Ticks;
            if(webImageCache.TryGetValue(path,out var cached)&&cached.Stamp==stamp&&cached.Length==info.Length)return (JsonObject)cached.Asset.DeepClone();
            string? mime=Path.GetExtension(path).ToLowerInvariant() switch{".png"=>"image/png",".jpg" or ".jpeg"=>"image/jpeg",".gif"=>"image/gif",".webp"=>"image/webp",".bmp"=>"image/bmp",_=>null};
            if(mime is null)return null;
            var bytes=File.ReadAllBytes(path);var token=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var asset=new JsonObject{["Kind"]="image",["SourceKind"]="local",["Token"]=token,["Url"]="data:"+mime+";base64,"+Convert.ToBase64String(bytes),["ContentType"]=mime,["Revision"]=token};
            if(webImageCache.Count>=128)webImageCache.Clear();webImageCache[path]=(stamp,info.Length,asset);
            return (JsonObject)asset.DeepClone();
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(ArgumentException){return null;}
    }
}







