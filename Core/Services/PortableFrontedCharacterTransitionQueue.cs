// Ported from neo-bpsys-wpf FrontedCharacterTransitionQueue (GPL-3.0).
// The match/selection service owns all authoritative state. This queue only changes retained presentation.
using System.ComponentModel;
using neo_bpsys_wpf.Core.Abstractions.Services;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;

namespace neo_bpsys_wpf.Core.Services;

public sealed record PortableCharacterTransitionRequest(string WindowType,string TransitionType,string? TargetBehaviorGuid,
    string TargetDisplayName,IReadOnlyDictionary<string,object?> Payload);

public sealed class PortableFrontedCharacterTransitionQueue : ICharacterTransitionQueue, IDisposable
{
    readonly PortableSharedDataService shared;
    readonly Func<IReadOnlyList<PortableCharacterTransitionRequest>,Func<Task>,CancellationToken,Task> orchestrate;
    readonly Func<string,string?> resolveGuid;
    readonly Action<Action> dispatch;
    readonly Action<Exception>? diagnostic;
    readonly object gate=new();
    readonly Player?[] presented=new Player?[5];
    readonly Task[] tails=Enumerable.Repeat(Task.CompletedTask,5).ToArray();
    readonly HashSet<Task> running=[];
    readonly SemaphoreSlim manualGate=new(1);
    CancellationTokenSource generation=new();
    Game? game;
    GameProgress progress;
    bool disposed,manualBatch;
    public event Action? Changed;
    public PortableFrontedCharacterTransitionQueue(PortableSharedDataService shared,
        Func<IReadOnlyList<PortableCharacterTransitionRequest>,Func<Task>,CancellationToken,Task> orchestrate,
        Func<string,string?> resolveGuid, Action<Action>? dispatch=null,Action<Exception>? diagnostic=null)
    {
        this.shared=shared;this.orchestrate=orchestrate;this.resolveGuid=resolveGuid;
        this.dispatch=dispatch??(action=>action());this.diagnostic=diagnostic;
        shared.CurrentGameChanged+=OnGameContextChanged;
        shared.GameProgressChanged+=OnGameContextChanged;
        shared.TeamSwapped+=OnTeamSwapped;
        EnsureCurrentGame();
    }
    Player Actual(int slot)=>slot==4?shared.CurrentGame.HunPlayer:shared.CurrentGame.SurPlayerList[slot];
    void OnGameContextChanged(object? sender,EventArgs args)=>dispatch(EnsureCurrentGame);
    void OnTeamSwapped(object? sender,EventArgs args)=>dispatch(SynchronizeImmediately);
    public void EnsureCurrentGame()
    {
        bool changed=false;
        lock(gate)
        {
            if(disposed)return;
            var current=shared.CurrentGame;
            if(ReferenceEquals(game,current)&&progress==current.GameProgress)return;
            UnsubscribeActual();
            CancelGenerationLocked();
            game=current;progress=current.GameProgress;
            for(int slot=0;slot<5;slot++)
            {
                var actual=Actual(slot);
                presented[slot]??=new Player(actual.Member);
                presented[slot]!.Member=actual.Member;
                presented[slot]!.Character=actual.Character;
                actual.PropertyChanged+=ActualMemberChanged;
            }
            changed=true;
        }
        if(changed)Changed?.Invoke();
    }
    void UnsubscribeActual()
    {
        if(game is null)return;
        foreach(var player in game.SurPlayerList)player.PropertyChanged-=ActualMemberChanged;
        game.HunPlayer.PropertyChanged-=ActualMemberChanged;
    }
    void ActualMemberChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName!=nameof(Player.Member)||sender is not Player actual)return;
        dispatch(()=>{
            lock(gate)
            {
                if(disposed||game is null)return;
                for(int slot=0;slot<5;slot++)if(ReferenceEquals(Actual(slot),actual)){presented[slot]!.Member=actual.Member;break;}
            }
            Changed?.Invoke();
        });
    }
    public IReadOnlyList<Player> GetSurvivorPlayers(){EnsureCurrentGame();lock(gate)return presented.Take(4).Select(x=>x!).ToArray();}
    public Player GetHunterPlayer(){EnsureCurrentGame();lock(gate)return presented[4]!;}
    public bool TryGetPresentation(string path,out Player? player,out string tail)
    {
        player=null;tail="";int slot;
        const string sur="CurrentGame.SurPlayerList[",hun="CurrentGame.HunPlayer.";
        if(path.StartsWith(sur,StringComparison.Ordinal)&&path.Length>sur.Length+3&&
            path[sur.Length] is >= '0' and <= '3'&&path[sur.Length+1]==']'&&path[sur.Length+2]=='.')
        {slot=path[sur.Length]-'0';tail=path[(sur.Length+3)..];}
        else if(path.StartsWith(hun,StringComparison.Ordinal)){slot=4;tail=path[hun.Length..];}
        else return false;
        if(tail!="Character"&&!tail.StartsWith("Character.",StringComparison.Ordinal)&&
            tail is not ("PictureShown" or "PictureShownWithFullCharacter" or "PictureShownHeader"))return false;
        EnsureCurrentGame();lock(gate){if(disposed)return false;player=presented[slot];return player is not null;}
    }
    public void EnqueuePick(Camp camp,int index,Character? oldCharacter,Character? newCharacter)
    {
        EnsureCurrentGame();
        var slot=camp==Camp.Sur?index:4;if(slot<0||slot>4||camp==Camp.Sur&&slot==4)throw new ArgumentOutOfRangeException(nameof(index));
        lock(gate)
        {
            if(disposed||manualBatch)return;
            EnqueueLocked([slot],[newCharacter],()=>[PickRequest(camp,index,oldCharacter,newCharacter)]);
        }
    }
    public void EnqueueSwap(int source,int target,Character? sourceCharacter,Character? targetCharacter)
    {
        EnsureCurrentGame();
        if(source is <0 or >3||target is <0 or >3)throw new ArgumentOutOfRangeException(nameof(source));
        lock(gate)
        {
            if(disposed||manualBatch||source==target)return;
            EnqueueLocked([source,target],[targetCharacter,sourceCharacter],()=>SwapRequests(source,target));
        }
    }
    PortableCharacterTransitionRequest PickRequest(Camp camp,int index,Character? oldCharacter,Character? newCharacter)
    {
        var name=camp==Camp.Sur?$"SurPick{index}":"HunPick";var guid=resolveGuid(name);
        var data=new Dictionary<string,object?>();
        Add(data,"Camp",camp.ToString());Add(data,"PlayerIndex",index);Add(data,"TargetBehaviorGuid",guid);
        Add(data,"OldCharacterName",oldCharacter?.Name);Add(data,"NewCharacterName",newCharacter?.Name);
        Add(data,"OldCharacterId",oldCharacter?.Name);Add(data,"NewCharacterId",newCharacter?.Name);
        Add(data,"HasOldCharacter",!string.IsNullOrWhiteSpace(oldCharacter?.Name));Add(data,"HasNewCharacter",!string.IsNullOrWhiteSpace(newCharacter?.Name));
        return new("BpWindow","Selection.CharacterPick",guid,name,data);
    }
    IReadOnlyList<PortableCharacterTransitionRequest> SwapRequests(int source,int target)
    {
        var sourceName=$"SurPick{source}";var targetName=$"SurPick{target}";
        var sourceGuid=resolveGuid(sourceName);var targetGuid=resolveGuid(targetName);
        var payload=new Dictionary<string,object?>();
        Add(payload,"SourceIndex",source);Add(payload,"TargetIndex",target);Add(payload,"SourceBehaviorGuid",sourceGuid);Add(payload,"TargetBehaviorGuid",targetGuid);
        return [new("BpWindow","Selection.CharacterSwap",sourceGuid,sourceName,new Dictionary<string,object?>(payload)),new("BpWindow","Selection.CharacterSwap",targetGuid,targetName,new Dictionary<string,object?>(payload))];
    }
    static void Add(Dictionary<string,object?> payload,string key,object? value){payload[key]=value;payload["Event."+key]=value;}
    void EnqueueLocked(int[] slots,Character?[] final,Func<IReadOnlyList<PortableCharacterTransitionRequest>> requestFactory)
    {
        var token=generation.Token;var context=game;var expectedProgress=progress;
        Task predecessor=Task.WhenAll(slots.Select(slot=>tails[slot]));
        var completion=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach(int slot in slots)tails[slot]=completion.Task;
        var run=RunQueuedAsync(predecessor,slots,final,requestFactory,context,expectedProgress,token,completion);
        running.Add(run);
        _=run.ContinueWith(_=>{lock(gate)running.Remove(run);},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
    }
    async Task RunQueuedAsync(Task predecessor,int[] slots,Character?[] final,
        Func<IReadOnlyList<PortableCharacterTransitionRequest>> requestFactory,Game? context,GameProgress expectedProgress,
        CancellationToken token,TaskCompletionSource completion)
    {
        int applied=0;
        Task ApplyOnce()
        {
            if(Interlocked.Exchange(ref applied,1)!=0)return Task.CompletedTask;
            return OnOwnerAsync(()=>{
                bool changed=false;
                lock(gate)
                {
                    if(disposed||token.IsCancellationRequested||!ReferenceEquals(game,context)||progress!=expectedProgress)return;
                    for(int i=0;i<slots.Length;i++)presented[slots[i]]!.Character=final[i];
                    changed=true;
                }
                if(changed)Changed?.Invoke();
            });
        }
        try
        {
            await predecessor.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            IReadOnlyList<PortableCharacterTransitionRequest>? requests=null;
            await OnOwnerAsync(()=>{token.ThrowIfCancellationRequested();requests=requestFactory();});
            token.ThrowIfCancellationRequested();
            await orchestrate(requests!,ApplyOnce,token).WaitAsync(token);
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){}
        catch(Exception ex){diagnostic?.Invoke(ex);}
        finally
        {
            if(!token.IsCancellationRequested)
                try{await ApplyOnce();}catch(Exception ex){diagnostic?.Invoke(ex);}
            completion.TrySetResult();
        }
    }
    Task OnOwnerAsync(Action action)
    {
        var tcs=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try{dispatch(()=>{try{action();tcs.TrySetResult();}catch(Exception ex){tcs.TrySetException(ex);}});}
        catch(Exception ex){tcs.TrySetException(ex);}
        return tcs.Task;
    }
    void CancelGenerationLocked()
    {
        var previous=generation;var prior=running.ToArray();
        var cancellation=previous.CancelAsync();
        generation=new CancellationTokenSource();
        Array.Fill(tails,Task.CompletedTask);
        _=Task.WhenAll(prior.Append(cancellation)).ContinueWith(_=>previous.Dispose(),TaskScheduler.Default);
    }
    void SyncSlotsLocked(){for(int slot=0;slot<5;slot++){var actual=Actual(slot);presented[slot]!.Member=actual.Member;presented[slot]!.Character=actual.Character;}}
    public void SynchronizeImmediately()
    {
        EnsureCurrentGame();
        lock(gate){if(disposed||manualBatch)return;CancelGenerationLocked();SyncSlotsLocked();}
        Changed?.Invoke();
    }
    public Task WaitForIdleAsync(CancellationToken cancellationToken=default){lock(gate)return Task.WhenAll(tails).WaitAsync(cancellationToken);}
    public async Task<T> RunManualSyncAsync<T>(Func<Task<T>> applyAsync,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(applyAsync);
        await manualGate.WaitAsync(cancellationToken);
        try
        {
            Character?[] before=[];Game? manualGame=null;GameProgress manualProgress=default;Task[] previous=[];
            await OnOwnerAsync(()=>{
                EnsureCurrentGame();lock(gate){
                    if(disposed)throw new ObjectDisposedException(nameof(PortableFrontedCharacterTransitionQueue));
                    CancelGenerationLocked();previous=running.ToArray();before=presented.Select(p=>p!.Character).ToArray();
                    manualGame=game;manualProgress=progress;manualBatch=true;
                }
            });
            try{await Task.WhenAll(previous).WaitAsync(TimeSpan.FromMilliseconds(1500),cancellationToken);}catch(TimeoutException){}
            T result;
            try{Task<T>? operation=null;await OnOwnerAsync(()=>operation=applyAsync());result=await operation!;}
            catch{throw;}
            await OnOwnerAsync(()=>{
                lock(gate)manualBatch=false;
                EnsureCurrentGame();
                if(cancellationToken.IsCancellationRequested){SynchronizeImmediately();return;}
                lock(gate){
                    if(disposed||!ReferenceEquals(game,manualGame)||progress!=manualProgress)return;
                    for(int slot=0;slot<5;slot++)
                    {
                        int index=slot;var old=before[slot];var newValue=Actual(slot).Character;
                        if(string.Equals(old?.Name,newValue?.Name,StringComparison.Ordinal)){presented[slot]!.Character=newValue;continue;}
                        var camp=slot==4?Camp.Hun:Camp.Sur;int playerIndex=slot==4?-1:slot;
                        EnqueueLocked([index],[newValue],()=>[PickRequest(camp,playerIndex,old,newValue)]);
                    }
                }
                Changed?.Invoke();
            });
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
        catch
        {
            await OnOwnerAsync(()=>{lock(gate)manualBatch=false;SynchronizeImmediately();});throw;
        }
        finally
        {
            lock(gate)manualBatch=false;
            manualGate.Release();
        }
    }
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;disposed=true;
            shared.CurrentGameChanged-=OnGameContextChanged;shared.GameProgressChanged-=OnGameContextChanged;shared.TeamSwapped-=OnTeamSwapped;
            UnsubscribeActual();CancelGenerationLocked();generation.Dispose();
            foreach(var p in presented)if(p is not null){p.Character=null;p.Member=new Member(Camp.Sur);}
            game=null;
        }
    }
}
