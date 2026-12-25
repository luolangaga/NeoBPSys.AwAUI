// GPL-3.0 adaptation of upstream SmartBpReconciliationService, AutomaticMapping and operation ordering.
namespace NeoBPSys.AwAUI.Ocr;
public enum BpSyncAction { None, BanSur, BanHun, PickSur, PickHun, DistributeChara, PickSurTalent, PickHunTalent }
public enum BpSyncSlotState { Pending, CommittedEmpty, CommittedCharacter }
public enum BpSyncOperationKind { SetCharacter, CommitEmpty, SwapSurvivors }
public sealed record BpSyncWorkflowStep(int Step,BpSyncAction Action,IReadOnlyList<int> Indexes);
public sealed record BpSyncSlot(SmartBpRecognitionRegion Region,int Index,string? Character,BpSyncSlotState State,string? PlayerId=null);
public sealed record BpSyncHost(Guid GameId,int Progress,string TeamIdentity,int GuidanceStep,bool GuidanceStarted,IReadOnlyList<BpSyncWorkflowStep> Workflow,IReadOnlyList<BpSyncSlot> Slots);
public sealed record BpSyncOperation(BpSyncOperationKind Kind,SmartBpRecognitionRegion Region,int Index,string? Before,string? After,BpSyncSlotState BeforeState,double Confidence,string Evidence,int? OtherIndex=null,string? OtherBefore=null,BpSyncSlotState? OtherBeforeState=null);
public sealed record BpForceSyncPlan(BpSyncHost Before,string Phase,long EvidenceSequence,IReadOnlyList<BpSyncOperation> Operations,int? TargetGuidanceStep,IReadOnlyList<string> Diagnostics);
public static class BpForceSyncPlanner
{
    static readonly SmartBpRecognitionRegion[] Order=[SmartBpRecognitionRegion.RightTop,SmartBpRecognitionRegion.LeftTop,SmartBpRecognitionRegion.LeftBottom,SmartBpRecognitionRegion.RightBottom];
    public static BpSyncAction MapPhase(string phase)=>phase switch
    { "屏蔽求生者"=>BpSyncAction.BanSur,"屏蔽监管者"=>BpSyncAction.BanHun,"选择求生者"=>BpSyncAction.PickSur,"求生者选择角色中"=>BpSyncAction.DistributeChara,"选择监管者"=>BpSyncAction.PickHun,"求生者选择天赋中"=>BpSyncAction.PickSurTalent,"监管者选择天赋中"=>BpSyncAction.PickHunTalent,_=>BpSyncAction.None};
    static BpSyncAction Action(SmartBpRecognitionRegion region)=>region switch{SmartBpRecognitionRegion.RightTop=>BpSyncAction.BanSur,SmartBpRecognitionRegion.LeftTop=>BpSyncAction.BanHun,SmartBpRecognitionRegion.LeftBottom=>BpSyncAction.PickSur,SmartBpRecognitionRegion.RightBottom=>BpSyncAction.PickHun,_=>BpSyncAction.None};
    static bool IsBusiness(BpSyncAction a)=>a is BpSyncAction.BanSur or BpSyncAction.BanHun or BpSyncAction.PickSur or BpSyncAction.PickHun;
    static IEnumerable<SmartBpRecognizedPlayerCharacterSlot> Read(SmartBpEvidence e,SmartBpRecognitionRegion region)=>e.Regions.TryGetValue(region,out var p)?p.Result.PickedHun is {} h?[h]:p.Result.Slots:[];
    static bool Safe(SmartBpRecognizedPlayerCharacterSlot s)=>s.IsAutoApplySafe&&s.RecognitionConfidence>=.9;
    static bool Selected(SmartBpRecognizedPlayerCharacterSlot s)=>Safe(s)&&s.SlotState==SmartBpRecognizedSlotState.Selected&&!SmartBpBusinessStateParser.IsUnselected(s.CharacterName);
    static bool SameAction(BpSyncWorkflowStep a,BpSyncWorkflowStep b)=>a.Step==b.Step&&a.Action==b.Action&&a.Indexes.SequenceEqual(b.Indexes);
    public static bool SameHost(BpSyncHost a,BpSyncHost b)=>a.GameId==b.GameId&&a.Progress==b.Progress&&a.TeamIdentity==b.TeamIdentity&&a.GuidanceStarted==b.GuidanceStarted&&a.GuidanceStep==b.GuidanceStep&&
        a.Slots.SequenceEqual(b.Slots)&&a.Workflow.Count==b.Workflow.Count&&a.Workflow.Zip(b.Workflow).All(p=>SameAction(p.First,p.Second));
    static SmartBpRecognitionRegion? Region(BpSyncAction action)=>action switch{BpSyncAction.BanSur=>SmartBpRecognitionRegion.RightTop,BpSyncAction.BanHun=>SmartBpRecognitionRegion.LeftTop,BpSyncAction.PickSur or BpSyncAction.DistributeChara or BpSyncAction.PickSurTalent=>SmartBpRecognitionRegion.LeftBottom,BpSyncAction.PickHun or BpSyncAction.PickHunTalent=>SmartBpRecognitionRegion.RightBottom,_=>null};
    static IEnumerable<int> Indexes(BpSyncWorkflowStep step)=>step.Action==BpSyncAction.PickHun?[0]:step.Indexes;
    static bool Complete(BpSyncWorkflowStep step,IReadOnlyDictionary<(SmartBpRecognitionRegion,int),BpSyncSlot> slots)=>!IsBusiness(step.Action)||Region(step.Action) is {} r&&Indexes(step).All(i=>slots.TryGetValue((r,i),out var s)&&s.State!=BpSyncSlotState.Pending);
    static BpSyncWorkflowStep? ObservedTarget(BpSyncHost host,SmartBpEvidence evidence)
    {
       if(!host.GuidanceStarted)return null;
       var action=MapPhase(evidence.Phase);var steps=host.Workflow.Where(x=>x.Action==action).OrderBy(x=>x.Step).ToArray();
       if(steps.Length==0)return null;if(!IsBusiness(action))return steps.FirstOrDefault(x=>x.Step>=host.GuidanceStep)??steps[^1];
       var region=Region(action)!.Value;var selected=Read(evidence,region).Where(Selected).Select(s=>s.Index).ToHashSet();
       var slots=host.Slots.ToDictionary(s=>(s.Region,s.Index));
       var latest=steps.LastOrDefault(s=>Indexes(s).Any(selected.Contains));
       var compatible=steps.LastOrDefault(s=>s.Step<=host.GuidanceStep);
       // Original bridge confirmation: only traverse alternating steps when all intervening business
       // slots are completed or explicitly observed with safe current-frame selections.
       BpSyncWorkflowStep? bridge=null;
       for(int i=1;i<steps.Length;i++){
         var a=steps[i-1];var b=steps[i];var between=host.Workflow.Where(s=>s.Step>=a.Step&&s.Step<b.Step&&IsBusiness(s.Action)).ToArray();
         if(between.Any(s=>s.Action!=action)&&between.All(s=>Complete(s,slots)||Region(s.Action) is {} sr&&Indexes(s).All(index=>Read(evidence,sr).Any(o=>o.Index==index&&Selected(o)))))bridge=b;
       }
       return new[]{steps[0],latest,compatible,bridge}.Where(s=>s!=null).OrderByDescending(s=>s!.Step).First();
    }
    static bool Locked(string phase,BpSyncHost host)
    {
       var active=host.Workflow.FirstOrDefault(s=>s.Step==host.GuidanceStep)?.Action;
       if(phase=="求生者选择角色中")return true;
       if(host.GuidanceStarted&&active==BpSyncAction.PickSur)return false;
       return active is BpSyncAction.DistributeChara or BpSyncAction.PickSurTalent or BpSyncAction.PickHun or BpSyncAction.PickHunTalent||
          host.Workflow.Any(s=>s.Step<host.GuidanceStep&&s.Action==BpSyncAction.DistributeChara)||
          phase is "求生者选择角色中" or "求生者选择天赋中" or "选择监管者" or "监管者选择天赋中" or "天赋已锁定" or "即将进入区域选择" or "区域选择" or "求生者选择区域中" or "监管者选择区域中" or "等待游戏开始" or "加载中" or "对局中";
    }
    public static BpForceSyncPlan Build(BpSyncHost host,SmartBpEvidence evidence,long sequence,
        Func<SmartBpRecognitionRegion,string,string?> canonicalize)
    {
       var messages=new List<string>();var operations=new List<BpSyncOperation>();var slots=host.Slots.ToDictionary(s=>(s.Region,s.Index));var target=ObservedTarget(host,evidence);
       var gate=BpStableEvidenceTracker.Classify(evidence);
       if(gate.Kind is BpGateKind.Unknown or BpGateKind.TalentLocked or BpGateKind.Rules or BpGateKind.Lobby or BpGateKind.Transition or BpGateKind.PostBp)
           return new(host,evidence.Phase,sequence,[],null,["Scene explicitly outside character BP; force sync held."]);
       foreach(var r in Order){
          var desired=new Dictionary<int,(string? Name,SmartBpRecognizedPlayerCharacterSlot Evidence)>();
          var seen=new HashSet<int>();var conflicted=new HashSet<int>();
          bool identityLocked=r==SmartBpRecognitionRegion.LeftBottom&&Locked(evidence.Phase,host);
          foreach(var e in Read(evidence,r).OrderBy(s=>s.Index)){
             if(!Safe(e)){messages.Add($"{r}[{e.Index}] uncertain/unknown: not proposed.");continue;}
             int index=e.Index;
             if(identityLocked){
                if(string.IsNullOrWhiteSpace(e.PlayerId)){messages.Add($"Visual survivor slot {e.Index} lacks player ID in locked/distribution phase.");continue;}
                string normalized=SmartBpOcrTextResolver.NormalizeForMatch(e.PlayerId);
                var matched=host.Slots.Where(s=>s.Region==r&&!string.IsNullOrWhiteSpace(s.PlayerId)&&SmartBpOcrTextResolver.NormalizeForMatch(s.PlayerId)==normalized).ToArray();
                if(matched.Length!=1){messages.Add($"Visual survivor {e.Index}: player ID not uniquely identified.");continue;}index=matched[0].Index;
             }
             if(!slots.ContainsKey((r,index)))continue;
             if(!seen.Add(index)){conflicted.Add(index);continue;}
             if(e.SlotState==SmartBpRecognizedSlotState.Empty){
               // Original force-sync explicit empty policy: only earlier finished workflow steps.
               if(identityLocked||target is null||!host.Workflow.Any(s=>s.Action==Action(r)&&s.Step<target.Step&&Indexes(s).Contains(index))){messages.Add($"{r}[{index}] explicit empty not before target; kept.");continue;}
               desired[index]=(null,e);continue;
             }
             if(!Selected(e))continue;
             string? name=canonicalize(r,e.CharacterName);if(name==null){messages.Add($"{r}[{index}] canonical role unresolved; kept.");continue;}
             desired[index]=(name,e);
          }
          foreach(int i in conflicted){desired.Remove(i);messages.Add($"{r}[{i}] conflicting visual targets; skipped.");}
          // Recheck the projected group after removing conflicting operations. A duplicate can appear
          // only after another rejected operation, so repeat until there are no conflict proposals.
          for(int loop=0;loop<4;loop++){
             var final=slots.Values.Where(s=>s.Region==r).Select(s=>(s.Index,Character:desired.TryGetValue(s.Index,out var d)?d.Name:s.Character)).ToArray();
             var conflicts=final.Where(s=>s.Character!=null).GroupBy(s=>s.Character,StringComparer.Ordinal).Where(g=>g.Count()>1).SelectMany(g=>g.Select(x=>x.Index)).ToArray();
             var removed=conflicts.Where(i=>desired.ContainsKey(i)).ToArray();if(removed.Length==0)break;
             foreach(var i in removed){desired.Remove(i);messages.Add($"{r}[{i}] duplicate projected character; skipped.");}
          }
          foreach(var pair in desired.OrderBy(k=>k.Key)){
            int index=pair.Key;string? name=pair.Value.Name;var ev=pair.Value.Evidence;var existing=slots[(r,index)];
            if(existing.Character==name&&existing.State==(name==null?BpSyncSlotState.CommittedEmpty:BpSyncSlotState.CommittedCharacter))continue;
            if(identityLocked&&name!=null){
              // If assignment is a permutation of existing selected characters, use original
              // SwapSurvivors strategy with both old slots explicitly in the preview, no transient duplicate.
              var other=slots.Values.FirstOrDefault(s=>s.Region==r&&s.Index!=index&&s.Character==name);
              if(other!=null&&desired.ContainsKey(other.Index)){
                operations.Add(new(BpSyncOperationKind.SwapSurvivors,r,index,existing.Character,name,existing.State,ev.RecognitionConfidence,$"Player ID {ev.PlayerId}: {ev.CharacterName}",other.Index,other.Character,other.State));
                slots[(r,index)]=existing with{Character=other.Character,State=other.State};slots[(r,other.Index)]=other with{Character=existing.Character,State=existing.State};continue;
              }
            }
            operations.Add(new(name==null?BpSyncOperationKind.CommitEmpty:BpSyncOperationKind.SetCharacter,r,index,existing.Character,name,existing.State,ev.RecognitionConfidence,$"{ev.CharacterName} / {ev.PlayerId??"-"} / {ev.RecognitionReason??"current frame"}"));
            slots[(r,index)]=existing with{Character=name,State=name==null?BpSyncSlotState.CommittedEmpty:BpSyncSlotState.CommittedCharacter};
          }
       }
       int? finalStep=null;var candidates=host.Workflow.Where(s=>s.Action==MapPhase(evidence.Phase)).OrderBy(s=>s.Step).ToArray();
       if(host.GuidanceStarted&&candidates.Length>0)
          finalStep=(IsBusiness(candidates[0].Action)?candidates.FirstOrDefault(s=>!Complete(s,slots))??candidates[^1]:candidates.FirstOrDefault(s=>s.Step>=host.GuidanceStep)??candidates[^1]).Step;
       return new(host,evidence.Phase,sequence,operations,finalStep,messages);
    }
    public static BpSyncHost ProjectOperation(BpSyncHost before,BpSyncOperation operation)
    {
       var target=before.Slots.FirstOrDefault(s=>s.Region==operation.Region&&s.Index==operation.Index)??throw new InvalidDataException("Target missing");
       if(target.Character!=operation.Before||target.State!=operation.BeforeState)throw new InvalidDataException("Plan source slot changed");
       BpSyncSlot? other=null;
       if(operation.Kind==BpSyncOperationKind.SwapSurvivors){
         if(operation.OtherIndex is not {} index||operation.Region!=SmartBpRecognitionRegion.LeftBottom)throw new InvalidDataException("Invalid swap");
         other=before.Slots.FirstOrDefault(s=>s.Region==operation.Region&&s.Index==index)??throw new InvalidDataException("Swap source missing");
         if(other.Character!=operation.OtherBefore||other.State!=operation.OtherBeforeState||other.Character!=operation.After)throw new InvalidDataException("Swap source changed");
       }
       return before with {Slots=before.Slots.Select(s=>s.Region!=operation.Region?s:s.Index==operation.Index?
          s with {Character=operation.After,State=other?.State??(operation.Kind==BpSyncOperationKind.CommitEmpty?BpSyncSlotState.CommittedEmpty:BpSyncSlotState.CommittedCharacter)}:
          other!=null&&s.Index==other.Index?s with{Character=target.Character,State=target.State}:s).ToArray()};
    }}
