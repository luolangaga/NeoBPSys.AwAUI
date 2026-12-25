using System.Threading.Channels;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services;

int count=0;
void Check(bool condition,string label){if(!condition)throw new Exception("FAIL "+label);Console.WriteLine("PASS "+label);count++;}
string root=Path.Combine(Path.GetTempPath(),"NeoBP-QueueFixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
try{
    using var shared=new PortableSharedDataService(new Settings(),root);
    shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
    var a=new Character("A",Camp.Sur,"a","a","a");
    var b=new Character("B",Camp.Sur,"b","b","b");
    var c=new Character("C",Camp.Sur,"c","c","c");
    var d=new Character("D",Camp.Sur,"d","d","d");
    var batches=Channel.CreateUnbounded<Batch>();
    bool fail=false;
    async Task Orchestrate(IReadOnlyList<PortableCharacterTransitionRequest> requests,Func<Task> apply,CancellationToken ct)
    {
        if(fail){fail=false;throw new InvalidOperationException("synthetic transition driver failure");}
        var batch=new Batch(requests);
        await batches.Writer.WriteAsync(batch,ct);
        await batch.Exit.Task.WaitAsync(ct);
        await apply();await apply(); // Deliberately duplicate callback; queue must act once.
        batch.Applied.TrySetResult();
        await batch.Enter.Task.WaitAsync(ct);
    }
    async Task<Batch> Next()=>await batches.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));
    async Task Complete(Batch batch){batch.Exit.TrySetResult();await batch.Applied.Task.WaitAsync(TimeSpan.FromSeconds(4));batch.Enter.TrySetResult();}
    using var queue=new PortableFrontedCharacterTransitionQueue(shared,Orchestrate,name=>name);
    var selection=new PortableCharacterSelectionService(shared,queue);
    int authority=0;selection.CharacterSelected+=(_,_)=>authority++;
    int changed=0;queue.Changed+=()=>Interlocked.Increment(ref changed);
    await selection.SelectSurvivorAsync(0,a,true,true);
    var first=await Next();
    Check(shared.CurrentGame.SurPlayerList[0].Character==a&&queue.GetSurvivorPlayers()[0].Character is null,"authority immediately commits; retained first slot still old");
    Check(first.Requests[0].TargetBehaviorGuid=="SurPick0"&&first.Requests[0].Payload["HasNewCharacter"] is true,"original typed pick target and payload");
    await selection.SelectSurvivorAsync(0,b,true,true);
    Check(shared.CurrentGame.SurPlayerList[0].Character==b&&queue.GetSurvivorPlayers()[0].Character is null&&!batches.Reader.TryRead(out _),"fast second pick queues same slot without overwriting old presentation");
    await selection.SelectSurvivorAsync(1,c,true,true);
    var parallel=await Next();
    Check(parallel.Requests[0].TargetDisplayName=="SurPick1","independent slot can transition concurrently");
    int beforeChanged=changed;
    first.Exit.TrySetResult();await first.Applied.Task.WaitAsync(TimeSpan.FromSeconds(4));
    Check(queue.GetSurvivorPlayers()[0].Character==a&&changed==beforeChanged+1,"exit midpoint presents first pick exactly once despite duplicated callback");
    Check(!batches.Reader.TryRead(out _),"same slot second pick waits prior enter");
    first.Enter.TrySetResult();var second=await Next();
    Check(second.Requests[0].Payload["OldCharacterName"]?.ToString()=="A"&&queue.GetSurvivorPlayers()[0].Character==a,"same-slot second event captures true previous authority/presentation");
    await selection.SwapSurvivorsAsync(0,1,true);
    Check(shared.CurrentGame.SurPlayerList[0].Character==c&&shared.CurrentGame.SurPlayerList[1].Character==b,"swap updates authoritative slots together");
    await Complete(second);
    Check(!batches.Reader.TryRead(out _),"swap waits both slot tails");
    await Complete(parallel);var swap=await Next();
    Check(swap.Requests.Count==2&&swap.Requests.All(x=>x.TransitionType=="Selection.CharacterSwap"),"swap shares one two-target transaction");
    beforeChanged=changed;swap.Exit.TrySetResult();await swap.Applied.Task.WaitAsync(TimeSpan.FromSeconds(4));
    Check(queue.GetSurvivorPlayers()[0].Character==c&&queue.GetSurvivorPlayers()[1].Character==b&&changed==beforeChanged+1,"both presented slots update in one midpoint callback");
    swap.Enter.TrySetResult();await queue.WaitForIdleAsync().WaitAsync(TimeSpan.FromSeconds(4));
    Check(queue.TryGetPresentation("CurrentGame.SurPlayerList[0].PictureShown",out var player,out var tail)&&player!.Character==c&&tail=="PictureShown"&&!queue.TryGetPresentation("CurrentGame.SurPlayerList[0].Data.Rescues",out _,out _),"typed binding only intercepts original presentation paths");
    int before=authority;
    await selection.SelectSurvivorAsync(0,d,true,true);
    var canceled=await Next();
    await selection.SelectSurvivorAsync(0,a,true,true);
    shared.NewGame();await queue.WaitForIdleAsync().WaitAsync(TimeSpan.FromSeconds(4));
    canceled.Exit.TrySetResult();canceled.Enter.TrySetResult();await Task.Delay(70);
    Check(queue.GetSurvivorPlayers()[0].Character is null&&shared.CurrentGame.SurPlayerList[0].Character is null&&!batches.Reader.TryRead(out _)&&authority==before+2,"new game cancels previous generation and pending same-slot presentation without duplicate authority");
    await selection.SelectSurvivorAsync(0,a,false,true);
    Check(queue.GetSurvivorPlayers()[0].Character==a,"nonanimated selection immediately synchronizes authority and presentation");
    await queue.RunManualSyncAsync(async()=>{
        await selection.SelectSurvivorAsync(0,b,true,true);
        await selection.SelectSurvivorAsync(0,c,true,true);
        return true;
    });
    var manual=await Next();
    Check(manual.Requests[0].Payload["OldCharacterName"]?.ToString()=="A"&&manual.Requests[0].Payload["NewCharacterName"]?.ToString()=="C"&&queue.GetSurvivorPlayers()[0].Character==a,"manual sync coalesces interim writes into final retained transition");
    await Complete(manual);await queue.WaitForIdleAsync();
    Check(queue.GetSurvivorPlayers()[0].Character==c&&shared.CurrentGame.SurPlayerList[0].Character==c&&!batches.Reader.TryRead(out _),"manual sync final state and exactly one visual transaction");
    using(var canceledManual=new CancellationTokenSource()){
        bool canceledBatch=false;
        try{
            await queue.RunManualSyncAsync(async()=>{
                await selection.SelectSurvivorAsync(0,a,true,true);
                canceledManual.Cancel();
                canceledManual.Token.ThrowIfCancellationRequested();
                return true;
            },canceledManual.Token);
        }catch(OperationCanceledException){canceledBatch=true;}
        Check(canceledBatch&&queue.GetSurvivorPlayers()[0].Character==a&&shared.CurrentGame.SurPlayerList[0].Character==a&&!batches.Reader.TryRead(out _),"canceled manual sync immediately restores authoritative presentation");
    }
    fail=true;
    await selection.SelectSurvivorAsync(1,d,true,true);
    await queue.WaitForIdleAsync().WaitAsync(TimeSpan.FromSeconds(4));
    Check(queue.GetSurvivorPlayers()[1].Character==d,"animation failure fails open to correct presentation");
    await selection.SelectSurvivorAsync(0,b,true,true);var close=await Next();
    queue.SynchronizeImmediately();
    close.Exit.TrySetResult();close.Enter.TrySetResult();await Task.Delay(50);
    Check(queue.GetSurvivorPlayers()[0].Character==b&&shared.CurrentGame.SurPlayerList[0].Character==b,"closing/reconnecting frontend synchronizes latest authority before old callbacks");
    if(args.Length!=1)throw new ArgumentException("Original BpWindow.behaviors.json expected");
    using var actualGraph=FrontedBehaviorRuntime.Load(args[0]);
    using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[0]));
    var actualSet=doc.RootElement.GetProperty("ControlBehaviorSets").EnumerateArray().First(s=>s.GetProperty("DisplayName").GetString()=="SurPick0");
    string actualGuid=actualSet.GetProperty("BehaviorGuid").GetString()!;
    var rawPayload=new Dictionary<string,object?>{["Camp"]="Sur",["PlayerIndex"]=0,["HasOldCharacter"]=true,["HasNewCharacter"]=true};
    using(var native=FrontedBehaviorRuntime.BeginControlledTransition([new("Selection.CharacterPick",actualGuid,"SurPick0",rawPayload)]))
    {
        Check(native.MatchedTargetCount>0&&actualGraph.IsExiting(actualGuid),"real original native graph matched and is in explicit exit stage");
        await native.ExitAsync();
        Check(actualGraph.IsExiting(actualGuid),"real graph exit finishes without implicit enter");
        await native.EnterAsync();
        Check(!actualGraph.IsExiting(actualGuid),"real graph enter only after explicit midpoint");
    }
    using(var cancellation=new CancellationTokenSource())
    {
        using var canceledNative=FrontedBehaviorRuntime.BeginControlledTransition([new("Selection.CharacterPick",actualGuid,"SurPick0",rawPayload)],cancellation.Token);
        var task=canceledNative.ExitAsync();
        cancellation.Cancel();
        try{await task;}catch(OperationCanceledException){}
        canceledNative.Dispose();
        Check(!actualGraph.IsExiting(actualGuid)&&actualGraph.Visual(actualGuid).Count==0,"canceling actual original native graph clears stale exit/visual state");
    }
    Console.WriteLine($"PASS {count}/{count} NativeAOT retained presentation and original graph tests");
}finally{if(root.StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(root).StartsWith("NeoBP-QueueFixture-"))Directory.Delete(root,true);}
sealed class Batch(IReadOnlyList<PortableCharacterTransitionRequest> requests){
 public IReadOnlyList<PortableCharacterTransitionRequest> Requests=>requests;
 public TaskCompletionSource Exit{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
 public TaskCompletionSource Applied{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
 public TaskCompletionSource Enter{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
}
