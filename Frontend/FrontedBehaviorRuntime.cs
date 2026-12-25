using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace NeoBPSys.AwAUI.Frontend;

/// <summary>Native AOT interpreter for the original FrontedBehaviors V1 JSON graph.</summary>
public sealed partial class FrontedBehaviorRuntime : IDisposable
{
    public sealed record Event(string Name,IReadOnlyDictionary<string,object?> Payload,string? Source);
    sealed record Entry(string Guid,string Display,JsonElement Behavior);
    sealed record Context(Entry Entry,Event Event,Event? StartEvent=null,Event? StopEvent=null);
    sealed record Run(CancellationTokenSource Cancel,bool Loop,Event? StartEvent=null);

    readonly Entry[] entries;
    readonly HashSet<string> subscribedEvents=new(StringComparer.Ordinal);
    readonly Dictionary<string,JsonElement[]> parts=new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string,ConcurrentDictionary<string,string>> visuals=new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string,Run> runs=new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string,Run> exits=new(StringComparer.OrdinalIgnoreCase);
    readonly object gate=new();
    readonly HashSet<string> targets=new(StringComparer.OrdinalIgnoreCase);
    static readonly IReadOnlyDictionary<string,string> EmptyVisual=new Dictionary<string,string>();
    bool disposed;
    public event Action? Changed;
    public Action<string>? Diagnostic {get;set;}
    static event Action<string,IReadOnlyDictionary<string,object?>,string?>? Published;
    static readonly ConcurrentDictionary<FrontedBehaviorRuntime,byte> ActiveRuntimes=new();
    public static void Publish(string eventType,IReadOnlyDictionary<string,object?> payload,string? source=null)=>Published?.Invoke(eventType,payload,source);
    public static bool HasEventSubscribers(string eventType){foreach(var active in ActiveRuntimes)if(active.Key.subscribedEvents.Contains(eventType))return true;return false;}
    public void CancelActiveAnimations(){lock(gate){foreach(var run in runs.Values)try{run.Cancel.Cancel();}catch(ObjectDisposedException){}runs.Clear();exits.Clear();}Signal();}
    public static void StopAllLoops(){foreach(var runtime in ActiveRuntimes.Keys)runtime.StopLoops();}
    void StopLoops(){foreach(var entry in entries.Where(e=>Str(e.Behavior,"Kind")=="Loop")){var context=new Context(entry,new Event("Manual.StopAllLoops",new Dictionary<string,object?>(),"AwAUI"));if(runs.TryGetValue(RunKey(context),out var run)&&run.Loop)StopLoop(context);}}
    public static FrontedBehaviorRuntime Load(string path)=>new(JsonDocument.Parse(File.ReadAllText(path)));
    public static FrontedBehaviorRuntime Empty()=>new(JsonDocument.Parse("{\"ControlBehaviorSets\":[]}"));
    FrontedBehaviorRuntime(JsonDocument doc)
    {
        using var ownedDocument=doc;
        if(!doc.RootElement.TryGetProperty("ControlBehaviorSets",out var sets)||sets.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("Behavior document must contain ControlBehaviorSets");
        var list=new List<Entry>();
        foreach(var set in sets.EnumerateArray())
        {
            var guid=Str(set,"BehaviorGuid");
            if(string.IsNullOrWhiteSpace(guid))continue;
            parts[guid]=Arr(set,"AnimationParts").Select(p=>p.Clone()).ToArray();
            foreach(var behavior in Arr(set,"Behaviors"))
                if(!behavior.TryGetProperty("Enabled",out var flag)||flag.ValueKind!=JsonValueKind.False)
                    list.Add(new(guid,Str(set,"DisplayName"),behavior.Clone()));
        }
        entries=list.ToArray();
        foreach(var entry in entries)
        {
            targets.Add(entry.Guid);
            var b=entry.Behavior;var kind=Str(b,"Kind");
            if(kind=="Loop"){AddSubscription(Prop(b,"StartTrigger"));foreach(var stop in Arr(b,"StopTriggers"))AddSubscription(stop);}else if(kind=="Transition")AddSubscription(Prop(b,"TransitionTrigger"));else if(kind=="OneShot")AddSubscription(Prop(b,"Trigger"));
            foreach(var graph in entry.Behavior.EnumerateObject().Where(p=>p.Name.EndsWith("Graph",StringComparison.Ordinal)))
                foreach(var node in Arr(graph.Value,"Nodes"))
                {
                    var target=Str(Prop(node,"Properties"),"Target");
                    if(target.StartsWith("guid:",StringComparison.OrdinalIgnoreCase))targets.Add(target[5..]);
                    else if(target.StartsWith("part:",StringComparison.OrdinalIgnoreCase))
                    {var values=target.Split(':',3);if(values.Length==3)targets.Add(values[1]);}
                }
        }
        Published+=Dispatch;ActiveRuntimes.TryAdd(this,0);
    }
    void AddSubscription(JsonElement trigger){var eventType=Str(trigger,"EventType");if(!string.IsNullOrEmpty(eventType))subscribedEvents.Add(eventType);}
    static JsonElement Prop(JsonElement e,string name)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(name,out var v)?v:default;
    static string Str(JsonElement e,string name,string fallback="")=>Prop(e,name) is var n&&n.ValueKind!=JsonValueKind.Undefined&&n.ValueKind!=JsonValueKind.Null?n.ToString():fallback;
    static IEnumerable<JsonElement> Arr(JsonElement e,string prop)=>Prop(e,prop) is var a&&a.ValueKind==JsonValueKind.Array?a.EnumerateArray():Enumerable.Empty<JsonElement>();
    static int Int(JsonElement e,string name,int fallback)=>int.TryParse(Str(e,name),NumberStyles.Integer,CultureInfo.InvariantCulture,out var v)?v:fallback;
    static string Key(string guid,string? part,string layer)=>guid+"|"+(part??"")+"|"+(layer.Equals("Content",StringComparison.OrdinalIgnoreCase)?"Content":"Control");
    public IReadOnlyList<JsonElement> Parts(string guid)=>parts.TryGetValue(guid,out var p)?p:Array.Empty<JsonElement>();
    public bool HasTarget(string guid)=>targets.Contains(guid);
    public bool IsExiting(string guid)=>exits.ContainsKey(guid);
    public IReadOnlyDictionary<string,string> Visual(string guid,string? part=null,string layer="Control")=>
        visuals.TryGetValue(Key(guid,part,layer),out var v)?new Dictionary<string,string>(v):EmptyVisual;
    static object? Resolve(string expression,Context c)
    {
        if(expression.StartsWith("Event.",StringComparison.Ordinal)||expression.StartsWith("StartEvent.",StringComparison.Ordinal)||expression.StartsWith("StopEvent.",StringComparison.Ordinal))
        {
            var payload=expression.StartsWith("StartEvent.",StringComparison.Ordinal)?c.StartEvent?.Payload:expression.StartsWith("StopEvent.",StringComparison.Ordinal)?c.StopEvent?.Payload:c.Event.Payload;var key=expression[(expression.IndexOf('.')+1)..];return payload is not null&&(payload.TryGetValue(key,out var v)||payload.TryGetValue(expression,out v)||payload.TryGetValue("Event."+key,out v))?v:null;
        }
        if(expression.StartsWith("Context.",StringComparison.Ordinal))return expression[8..] switch{"TriggerEventType"=>c.Event.Name,"CurrentControlDisplayName"=>c.Entry.Display,"BehaviorGuid"=>c.Entry.Guid,_=>null};
        return expression;
    }
    static string Text(object? v)=>v switch {null=>"",bool b=>b?"true":"false",JsonElement j when j.ValueKind==JsonValueKind.True=>"true",JsonElement j when j.ValueKind==JsonValueKind.False=>"false",IFormattable f=>f.ToString(null,CultureInfo.InvariantCulture),_=>v.ToString()??""};
    static bool Compare(object? left,string operation,object? right)
    {
        bool Equal(object? a,object? b)=>string.Equals(Text(a),Text(b),StringComparison.OrdinalIgnoreCase);
        bool Contains(object? a,object? b)=>a switch{
            JsonElement j when j.ValueKind==JsonValueKind.Array=>j.EnumerateArray().Any(v=>Equal(v,b)),
            IEnumerable items when a is not string=>items.Cast<object?>().Any(v=>Equal(v,b)),
            string text=>text.Split(',',StringSplitOptions.TrimEntries).Any(v=>Equal(v,b)),_=>false};
        return operation switch{"Equals"=>Equal(left,right),"NotEquals"=>!Equal(left,right),"Contains"=>Contains(left,right),"NotContains"=>!Contains(left,right),_=>false};
    }
    static bool Matches(JsonElement trigger,Context c)
    {
        if(trigger.ValueKind!=JsonValueKind.Object||!string.Equals(Str(trigger,"EventType"),c.Event.Name,StringComparison.Ordinal))return false;
        string source=Str(trigger,"Source");
        if(source.Length>0&&!string.Equals(source,c.Event.Source,StringComparison.Ordinal))return false;
        return Arr(trigger,"Filters").All(f=>Compare(Resolve(Str(f,"Left"),c),Str(f,"Operator","Equals"),
            Str(f,"RightValueKind")=="Expression"?Resolve(Str(f,"Right"),c):Str(f,"Right")));
    }
    public void Dispatch(string eventType,IReadOnlyDictionary<string,object?> payload,string? source=null)
    {
        if(disposed||!subscribedEvents.Contains(eventType))return;
        var e=new Event(eventType,new Dictionary<string,object?>(payload,StringComparer.OrdinalIgnoreCase),source);
        foreach(var entry in entries)
        {
            var c=new Context(entry,e);
            var b=entry.Behavior;string kind=Str(b,"Kind");
            if(kind=="Loop")
            {
                bool stop=Arr(b,"StopTriggers").Any(t=>Matches(t,c));
                bool start=Matches(Prop(b,"StartTrigger"),c);
                // A step update may end one loop and start another: stop takes precedence for the same behavior.
                if(stop)StopLoop(c);
                if(start&&!stop)Start(c,true);
            }
            else if(kind=="Transition"&&Matches(Prop(b,"TransitionTrigger"),c))Start(c,false,true);
            else if(kind=="OneShot"&&Matches(Prop(b,"Trigger"),c))Start(c,false);
        }
    }
    public sealed record ControlledTransitionRequest(string TransitionType,string? TargetBehaviorGuid,string TargetDisplayName,IReadOnlyDictionary<string,object?> Payload);
    sealed record ControlledEntry(FrontedBehaviorRuntime Runtime,Context Context,string Id,Run Run);
    /// <summary>External presentation orchestrator owns midpoint. No business mutation occurs in graph runtime.</summary>
    public sealed class ControlledTransition : IDisposable
    {
        readonly List<ControlledEntry> entries;
        readonly CancellationToken token;
        int disposed,exit,enter;
        internal ControlledTransition(IEnumerable<FrontedBehaviorRuntime> runtimes,IEnumerable<ControlledTransitionRequest> requests,CancellationToken token)
        {
            this.token=token;entries=[];
            foreach(var runtime in runtimes)foreach(var request in requests)
                entries.AddRange(runtime.RegisterControlled(request,token));
        }
        public int MatchedTargetCount=>entries.Count;
        public async Task ExitAsync()
        {
            if(Interlocked.Exchange(ref exit,1)!=0)return;
            token.ThrowIfCancellationRequested();
            await Task.WhenAll(entries.Select(e=>e.Runtime.RunControlledGraph(e,"ExitGraph"))).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        public async Task EnterAsync()
        {
            if(Interlocked.Exchange(ref enter,1)!=0)return;
            token.ThrowIfCancellationRequested();
            foreach(var item in entries)item.Runtime.EndControlledExit(item);
            await Task.WhenAll(entries.Select(e=>e.Runtime.RunControlledGraph(e,"EnterGraph"))).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        public void Dispose()
        {
            if(Interlocked.Exchange(ref disposed,1)!=0)return;
            foreach(var item in entries)item.Runtime.ReleaseControlled(item,token.IsCancellationRequested||Volatile.Read(ref enter)==0);
        }
    }
    public static ControlledTransition BeginControlledTransition(IEnumerable<ControlledTransitionRequest> requests,CancellationToken token=default)=>
        new(ActiveRuntimes.Keys,requests.ToArray(),token);
    IEnumerable<ControlledEntry> RegisterControlled(ControlledTransitionRequest request,CancellationToken token)
    {
        if(disposed)return [];
        var e=new Event(request.TransitionType,new Dictionary<string,object?>(request.Payload,StringComparer.OrdinalIgnoreCase),null);
        var matched=new List<ControlledEntry>();
        foreach(var entry in entries)
        {
            if(Str(entry.Behavior,"Kind")!="Transition")continue;
            if(!string.IsNullOrWhiteSpace(request.TargetBehaviorGuid)?!string.Equals(entry.Guid,request.TargetBehaviorGuid,StringComparison.OrdinalIgnoreCase):!string.Equals(entry.Display,request.TargetDisplayName,StringComparison.Ordinal))continue;
            var context=new Context(entry,e);
            if(!Matches(Prop(entry.Behavior,"TransitionTrigger"),context))continue;
            string id=RunKey(context);Run run;
            lock(gate)
            {
                if(disposed)break;
                if(runs.TryGetValue(id,out var previous))try{previous.Cancel.Cancel();}catch(ObjectDisposedException){}
                run=new(CancellationTokenSource.CreateLinkedTokenSource(token),false);
                runs[id]=run;exits[entry.Guid]=run;
            }
            matched.Add(new(this,context,id,run));
        }
        if(matched.Count>0)Signal();
        return matched;
    }
    async Task RunControlledGraph(ControlledEntry entry,string graph)
    {
        try{await Execute(Prop(entry.Context.Entry.Behavior,graph),entry.Context,entry.Run.Cancel.Token).ConfigureAwait(false);}
        catch(OperationCanceledException){}
        catch(Exception error){Diagnostic?.Invoke(entry.Context.Entry.Display+": "+error.Message);}
    }
    void EndControlledExit(ControlledEntry entry)
    {
        if(exits.TryRemove(new KeyValuePair<string,Run>(entry.Context.Entry.Guid,entry.Run)))Signal();
    }
    void ReleaseControlled(ControlledEntry entry,bool canceled)
    {
        if(canceled)try{entry.Run.Cancel.Cancel();}catch(ObjectDisposedException){}
        EndControlledExit(entry);
        bool owned=runs.TryRemove(new KeyValuePair<string,Run>(entry.Id,entry.Run));
        if(canceled&&owned)
        {
            string prefix=entry.Context.Entry.Guid+"|";
            foreach(var key in visuals.Keys.Where(k=>k.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)))visuals.TryRemove(key,out _);
            Signal();
        }
        entry.Run.Cancel.Dispose();
    }
    string RunKey(Context c)=>c.Entry.Guid+"|"+Str(c.Entry.Behavior,"BehaviorId",c.Entry.Display);
    void Start(Context c,bool loop,bool transition=false)
    {
        var id=RunKey(c);
        Run run;
        lock(gate)
        {
            if(disposed)return;
            if(runs.TryGetValue(id,out var old))
            {
                string policy=loop?Str(Prop(c.Entry.Behavior,"LoopPolicy"),"ReentryPolicy","IgnoreIfRunning"):Str(c.Entry.Behavior,"ReentryPolicy","InterruptPrevious");
                if(policy=="IgnoreIfRunning"&&old.Loop)return;
                try{old.Cancel.Cancel();}catch(ObjectDisposedException){}
            }
            run=new(new CancellationTokenSource(),loop,c.Event);runs[id]=run;
            if(loop)c=c with{StartEvent=c.Event};
            if(transition)exits[c.Entry.Guid]=run;
        }
        if(transition)Signal();
        _=RunAsync(c,id,run,transition);
    }
    async Task RunAsync(Context c,string id,Run run,bool transition)
    {
        var b=c.Entry.Behavior;var token=run.Cancel.Token;
        try
        {
            if(run.Loop)
            {
                await Execute(Prop(b,"StartGraph"),c,token).ConfigureAwait(false);
                var policy=Prop(b,"LoopPolicy");
                int repeat=Int(policy,"RepeatCount",-1),interval=Math.Clamp(Int(policy,"IntervalMs",0),0,60000);
                for(int i=0;repeat<0||i<repeat;i++)
                {
                    token.ThrowIfCancellationRequested();
                    await Execute(Prop(b,"LoopGraph"),c,token).ConfigureAwait(false);
                    // Prevent empty/in-place looping from monopolizing a thread.
                    await Task.Delay(Math.Max(16,interval),token).ConfigureAwait(false);
                }
            }
            else if(transition)
            {
                await Execute(Prop(b,"ExitGraph"),c,token).ConfigureAwait(false);
                if(exits.TryGetValue(c.Entry.Guid,out var active)&&ReferenceEquals(active,run))
                    exits.TryRemove(new KeyValuePair<string,Run>(c.Entry.Guid,run));
                Signal();
                await Execute(Prop(b,"EnterGraph"),c,token).ConfigureAwait(false);
            }
            else await Execute(Prop(b,"Graph"),c,token).ConfigureAwait(false);
        }
        catch(OperationCanceledException){}
        catch(Exception e){Diagnostic?.Invoke(c.Entry.Display+": "+e.Message);}
        finally
        {
            if(exits.TryRemove(new KeyValuePair<string,Run>(c.Entry.Guid,run)))Signal();
            runs.TryRemove(new KeyValuePair<string,Run>(id,run));run.Cancel.Dispose();
        }
    }
    void StopLoop(Context c)
    {
        var id=RunKey(c);Run? run;
        lock(gate)
        {
            if(disposed||!runs.TryRemove(id,out run))return;
            run.Cancel.Cancel();
        }
        if(Str(Prop(c.Entry.Behavior,"LoopPolicy"),"StopMode","RunStopGraph")=="RunStopGraph")
        {
            var stop=new Run(new CancellationTokenSource(),false);
            lock(gate){if(disposed){stop.Cancel.Dispose();return;}runs[id]=stop;}
            _=StopAsync(c with {StartEvent=run.StartEvent,StopEvent=c.Event},id,stop);
        }
    }
    async Task StopAsync(Context c,string id,Run run)
    {
        try{await Execute(Prop(c.Entry.Behavior,"StopGraph"),c,run.Cancel.Token).ConfigureAwait(false);}
        catch(OperationCanceledException){}
        catch(Exception e){Diagnostic?.Invoke(c.Entry.Display+": "+e.Message);}
        finally{runs.TryRemove(new KeyValuePair<string,Run>(id,run));run.Cancel.Dispose();}
    }
    async Task Execute(JsonElement graph,Context ctx,CancellationToken token)
    {
        var nodes=Arr(graph,"Nodes").Where(n=>Str(n,"NodeId").Length>0).ToDictionary(n=>Str(n,"NodeId"),StringComparer.Ordinal);
        var edges=Arr(graph,"Connections").ToArray();var visited= new ConcurrentDictionary<string,byte>(StringComparer.Ordinal);
        var start=nodes.Values.FirstOrDefault(n=>Str(n,"NodeType")=="flow.start");
        if(start.ValueKind!=JsonValueKind.Object)return;
        int steps=0;var pending=new ConcurrentBag<Task>();
        async Task Walk(JsonElement node)
        {
            token.ThrowIfCancellationRequested();if(Interlocked.Increment(ref steps)>1000)throw new InvalidDataException("Behavior graph traversal limit");
            string id=Str(node,"NodeId");if(!visited.TryAdd(id,0))return;
            var p=Prop(node,"Properties");string type=Str(node,"NodeType");
            JsonElement Next(string port)
            {
                var edge=edges.FirstOrDefault(e=>Str(e,"SourceNodeId")==id&&Str(e,"SourcePort")==port);
                return nodes.TryGetValue(Str(edge,"TargetNodeId"),out var dest)?dest:default;
            }
            Task Out(string port)=>Next(port) is var dest&&dest.ValueKind==JsonValueKind.Object?Walk(dest):Task.CompletedTask;
            switch(type)
            {
                case "flow.start":await Out("Out").ConfigureAwait(false);break;
                case "flow.end":break;
                case "flow.if":
                    await Out(Compare(Resolve(Str(p,"Left"),ctx),Str(p,"Operator","Equals"),Resolve(Str(p,"Right"),ctx))?"True":"False").ConfigureAwait(false);break;
                case "flow.parallel":
                    await Task.WhenAll(Enumerable.Range(1,Math.Clamp(Int(p,"BranchCount",3),1,20)).Select(i=>Out("Branch"+i))).ConfigureAwait(false);
                    await Out("Out").ConfigureAwait(false);break;
                case "flow.delay":await Task.Delay(Math.Clamp(Int(p,"DurationMs",0),0,60000),token).ConfigureAwait(false);await Out("Out").ConfigureAwait(false);break;
                case "action.setProperty": case "action.resetProperty": case "action.animateProperty":
                    var resolver=new NumericResolver(nodes,edges,ctx);
                    try{var action=Action(type,node,p,ctx,resolver,token);if(type=="action.animateProperty"&&Str(p,"WaitForCompletion","true").Equals("false",StringComparison.OrdinalIgnoreCase))pending.Add(action);else await action.ConfigureAwait(false);}catch(InvalidDataException error){Diagnostic?.Invoke(error.Message);}
                    await Out("Out").ConfigureAwait(false);break;
                case "action.log":Diagnostic?.Invoke(Str(p,"Message"));await Out("Out").ConfigureAwait(false);break;
                default:Diagnostic?.Invoke("Unsupported graph node: "+type);break;
            }
        }
        try{await Walk(start).ConfigureAwait(false);}finally{await Task.WhenAll(pending).ConfigureAwait(false);}
    }
    async Task Action(string kind,JsonElement node,JsonElement p,Context c,NumericResolver resolver,CancellationToken token)
    {
        string target=Str(p,"Target","Self"),guid=c.Entry.Guid;string? part=null;
        if(target.StartsWith("guid:",StringComparison.OrdinalIgnoreCase))guid=target[5..];
        else if(target.StartsWith("part:",StringComparison.OrdinalIgnoreCase))
        {var split=target.Split(':',3);if(split.Length!=3)return;guid=split[1];part=split[2];}
        else if(!target.Equals("Self",StringComparison.OrdinalIgnoreCase)){Diagnostic?.Invoke("Unknown behavior target: "+target);return;}
        string key=Key(guid,part,Str(p,"TargetLayer","Control")),property=Str(p,"PropertyName");
        if(property.Length==0)return;
        if(kind=="action.resetProperty")
        {
            if(property=="All")visuals.TryRemove(key,out _);
            else if(visuals.TryGetValue(key,out var v))v.TryRemove(property,out _);
            Signal();return;
        }
        void Set(string value){token.ThrowIfCancellationRequested();if(disposed)return;visuals.GetOrAdd(key,_=>new(StringComparer.OrdinalIgnoreCase))[property]=value;Signal();}
        if(kind=="action.setProperty"){Set(resolver.ResolveAction(node,"Value"));return;}
        string from=resolver.ResolveAction(node,"From","0"),to=resolver.ResolveAction(node,"To");
        int duration=Math.Clamp(Int(p,"DurationMs",0),0,60000);
        if(!TryNumber(from,out var a,out var unit)||!TryNumber(to,out var b,out var unit2)||unit!=unit2)
        {Set(to);return;}
        Set(from);if(duration==0){Set(to);return;}
        async Task Animate()
        {
            var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<duration)
            {
                await Task.Delay(16,token).ConfigureAwait(false);
                double x=Math.Clamp(timer.Elapsed.TotalMilliseconds/duration,0,1);
                string easing=Str(p,"Easing","Linear");
                double f=InterpolateProgress(easing,x);
                Set((a+(b-a)*f).ToString("0.####",CultureInfo.InvariantCulture)+unit);
            }
            Set(to);
        }
        // Bundled graph uses true; wait for each original duration to preserve sync and branch joins.
        await Animate().ConfigureAwait(false);
    }
    static bool TryNumber(string s,out double n,out string unit)
    {
        unit=s.EndsWith('%')?"%":s.EndsWith("px",StringComparison.OrdinalIgnoreCase)?"px":"";
        return double.TryParse(unit.Length==0?s:s[..^unit.Length],NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&double.IsFinite(n);
    }
    void Signal(){if(!disposed)Changed?.Invoke();}
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;disposed=true;Published-=Dispatch;ActiveRuntimes.TryRemove(this,out _);
            foreach(var run in runs.Values)try{run.Cancel.Cancel();}catch(ObjectDisposedException){}
            runs.Clear();exits.Clear();visuals.Clear();
        }
        // Keep JsonDocument alive until cancelled tasks finish; no unmanaged resource needs prompt release.
        // All graph JsonElements are held by the runtime and collected on release.
    }
}








