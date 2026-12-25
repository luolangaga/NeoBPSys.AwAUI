using AwAUI;
using AwAUI.UI;
using NeoBPSys.AwAUI.Ocr;
using neo_bpsys_wpf.Core.Services;
using CoreCamp=neo_bpsys_wpf.Core.Enums.Camp;
using CoreCommit=neo_bpsys_wpf.Core.Models.BpSlotCommitState;
using CoreCharacter=neo_bpsys_wpf.Core.Models.Character;
using CoreGame=neo_bpsys_wpf.Core.Models.Game;
using CoreAction=neo_bpsys_wpf.Core.Enums.GameAction;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly State<bool> forceSyncBusy=new(false);
    readonly State<string> forceSyncMessage=new("强制同步必须先预览并确认，不会在后台覆盖已提交的比赛。");
    CancellationTokenSource? forceSyncCancel;
    readonly State<ForceUndo?> forceUndoState=new((ForceUndo?)null);
    ForceUndo? forceUndo{get=>forceUndoState.Value;set=>forceUndoState.Value=value;}
    sealed record ForceBackup(CoreGame Game,BpSyncHost Host,CoreCharacter?[] SurBans,CoreCharacter?[] HunBans,CoreCharacter?[] SurPicks,CoreCharacter? HunPick,CoreCharacter?[] SurTeamRecordSur,CoreCharacter?[] SurTeamRecordHun,CoreCharacter?[] HunTeamRecordSur,CoreCharacter?[] HunTeamRecordHun,string Records);
    sealed record ForceUndo(ForceBackup Before,BpSyncHost After,string AfterRecords);
    static BpSyncAction SyncAction(CoreAction a)=>a switch
    {
      CoreAction.BanSur=>BpSyncAction.BanSur,CoreAction.BanHun=>BpSyncAction.BanHun,CoreAction.PickSur=>BpSyncAction.PickSur,CoreAction.PickHun=>BpSyncAction.PickHun,
      CoreAction.DistributeChara=>BpSyncAction.DistributeChara,CoreAction.PickSurTalent=>BpSyncAction.PickSurTalent,CoreAction.PickHunTalent=>BpSyncAction.PickHunTalent,_=>BpSyncAction.None
    };
    static BpSyncSlotState SyncState(CoreCommit c)=>c switch{CoreCommit.CommittedCharacter=>BpSyncSlotState.CommittedCharacter,CoreCommit.CommittedEmpty=>BpSyncSlotState.CommittedEmpty,_=>BpSyncSlotState.Pending};
    static CoreCommit HostState(BpSyncSlotState c)=>c switch{BpSyncSlotState.CommittedCharacter=>CoreCommit.CommittedCharacter,BpSyncSlotState.CommittedEmpty=>CoreCommit.CommittedEmpty,_=>CoreCommit.Pending};
    static CoreCamp SyncCamp(SmartBpRecognitionRegion r)=>r is SmartBpRecognitionRegion.LeftTop or SmartBpRecognitionRegion.RightBottom?CoreCamp.Hun:CoreCamp.Sur;
    BpSyncHost CaptureForceHost()
    {
       var g=game;var state=g.BpSlotCommitState;var gs=guidance.GetRuntimeSnapshot();var slots=new List<BpSyncSlot>();
       for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(g.CurrentSurBannedList.Count,state.SurvivorBans.Length);i++)slots.Add(new(SmartBpRecognitionRegion.RightTop,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.CurrentSurBannedList[i]),SyncState(state.SurvivorBans[i])));
       for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(g.CurrentHunBannedList.Count,state.HunterBans.Length);i++)slots.Add(new(SmartBpRecognitionRegion.LeftTop,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.CurrentHunBannedList[i]),SyncState(state.HunterBans[i])));
       for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(g.SurPlayerList.Count,state.SurvivorPicks.Length);i++)slots.Add(new(SmartBpRecognitionRegion.LeftBottom,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.SurPlayerList[i].Character),SyncState(state.SurvivorPicks[i]),g.SurPlayerList[i].Member.Name));
       slots.Add(new(SmartBpRecognitionRegion.RightBottom,0,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.HunPlayer.Character),SyncState(state.HunterPick),g.HunPlayer.Member.Name));
       string teamIdentity=$"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(g.SurTeam)}:{g.SurTeam.Name}|{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(g.HunTeam)}:{g.HunTeam.Name}|"+
          string.Join(",",g.SurPlayerList.Select(p=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p.Member)))+":"+System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(g.HunPlayer.Member);
       return new(g.Guid,(int)g.GameProgress,teamIdentity,gs.CurrentStepIndex,gs.IsStarted,gs.Workflow.Select(w=>new BpSyncWorkflowStep(w.StepIndex,SyncAction(w.Action),w.Indexes.ToArray())).ToArray(),slots);
    }
    static string RecordFingerprint(CoreGame g)
    {
       var lists=new[]{g.SurTeam.GlobalBannedSurRecordList.ToArray(),g.SurTeam.GlobalBannedHunRecordList.ToArray(),g.HunTeam.GlobalBannedSurRecordList.ToArray(),g.HunTeam.GlobalBannedHunRecordList.ToArray()};
       return string.Join("|",lists.Select(l=>l.Length+":"+string.Join("\u001f",l.Select(c=>c?.ImageFileName??""))));
    }
    ForceBackup CaptureForceBackup()
    {var g=game;return new(g,CaptureForceHost(),g.CurrentSurBannedList.ToArray(),g.CurrentHunBannedList.ToArray(),g.SurPlayerList.Select(p=>p.Character).ToArray(),g.HunPlayer.Character,
       g.SurTeam.GlobalBannedSurRecordList.ToArray(),g.SurTeam.GlobalBannedHunRecordList.ToArray(),g.HunTeam.GlobalBannedSurRecordList.ToArray(),g.HunTeam.GlobalBannedHunRecordList.ToArray(),RecordFingerprint(g));}
    string? CanonicalImage(SmartBpRecognitionRegion region,string raw)
    {var result=selection.ResolveCharacterDetailed(raw,SyncCamp(region));return result.IsAutoApplySafe&&result.Score>=.90?result.Character?.ImageFileName:null;}
    CoreCharacter? FindForceCharacter(SmartBpRecognitionRegion region,string image)
    {
       var dict=SyncCamp(region)==CoreCamp.Sur?shared.SurCharaDict:shared.HunCharaDict;
       var candidates=dict.Values.Where(c=>c.ImageFileName==image).Distinct().ToArray();return candidates.Length==1?candidates[0]:null;
    }
    string ForceRole(SmartBpRecognitionRegion r,string? image)=>image==null?"空":FindForceCharacter(r,image)?.Name??image;
    void OpenForceSyncPreview()
    {
       if(ocrBusy.Value||forceSyncBusy.Value){Report("请先停止持续识别，再生成强制同步预览。");return;}
       if(!IsOcrSourceCurrent()||smartBpEvidence is not {} evidence){Report("请先识别当前对局的画面；不使用过期或导入的快照。");return;}
       var before=CaptureForceBackup();var sequence=bpHistory?.Snapshot().LastOrDefault()?.Sequence??0;
       var plan=BpForceSyncPlanner.Build(before.Host,evidence,sequence,CanonicalImage);
       if(plan.Operations.Count==0&&(!plan.TargetGuidanceStep.HasValue||plan.TargetGuidanceStep==before.Host.GuidanceStep)){Report("无可安全提议的变化。"+string.Join("；",plan.Diagnostics.Take(3)));return;}
       bool record=recordGlobal.Value;
       ShowModal(()=>Box("column",Tx("强制同步 · 拟议变更","heading"),Tx($"目标对局 GUID {plan.Before.GameId} · 比赛进程 {game.GameProgress}"),
          Tx($"识别阶段 {plan.Phase} · 证据序号 {plan.EvidenceSequence} · 引导 {plan.Before.GuidanceStep} → {plan.TargetGuidanceStep?.ToString()??"保持"}"),
          Tx($"准备按原版顺序执行 {plan.Operations.Count} 项。可能修正已提交角色或已完成步骤的明确空位；不因未知数据清空。全局禁用记录按宿主操作规则同步。","subtitle"),
          Box("column",plan.Operations.Select(op=>(Node)Card($"{BpRegionLabel(op.Region)} #{op.Index+1} · {op.Kind}",
             Tx($"{ForceRole(op.Region,op.Before)} ({op.BeforeState}) → {ForceRole(op.Region,op.After)}"),
             op.OtherIndex is {} other?Tx($"同时交换 #{other+1}: {ForceRole(op.Region,op.OtherBefore)} → {ForceRole(op.Region,op.Before)}"):Tx(""),
             Tx($"OCR {op.Confidence:P0} · {op.Evidence}","subtitle"))).ToArray()),
          Box("column",plan.Diagnostics.Take(8).Select(d=>(Node)Tx(d,"subtitle")).ToArray()),
          Row(Btn("取消",CloseModal),TourTarget(Btn("确认应用全部拟议变更",()=>{CloseModal();_ = ApplyForceSync(plan,before,evidence,record);},"btn btn-primary"),"SmartBpForceApplyButton"))));
    }
    bool ForceContext(ForceBackup before)=>ReferenceEquals(game,before.Game)&&game.Guid==before.Host.GameId&&(int)game.GameProgress==before.Host.Progress&&CaptureForceHost().TeamIdentity==before.Host.TeamIdentity;
    async Task ApplyOneForceOperation(BpSyncOperation operation,bool record)
    {
       var camp=SyncCamp(operation.Region);int i=operation.Index;
       if(operation.Kind==BpSyncOperationKind.SwapSurvivors){await selection.SwapSurvivorsAsync(operation.OtherIndex!.Value,i,true);return;}
       if(operation.Kind==BpSyncOperationKind.CommitEmpty){
          if(operation.Region is SmartBpRecognitionRegion.RightTop or SmartBpRecognitionRegion.LeftTop)await selection.CommitEmptyBanAsync(camp,i,true);
          else if(camp==CoreCamp.Sur)await selection.CommitEmptySurvivorPickAsync(i,true);
          else await selection.CommitEmptyHunterPickAsync(true);
          return;
       }
       var ch=operation.After is {} image?FindForceCharacter(operation.Region,image):null;
       if(ch is null)throw new InvalidOperationException("角色目录已变化，无法应用该拟议角色。");
       if(operation.Region is SmartBpRecognitionRegion.RightTop or SmartBpRecognitionRegion.LeftTop)await selection.BanCharacterAsync(camp,i,ch,true);
       else if(camp==CoreCamp.Sur)await selection.SelectSurvivorAsync(i,ch,true,record);
       else await selection.SelectHunterAsync(ch,true,record);
    }
    void RestoreForceBackup(ForceBackup backup)
    {
       var g=backup.Game;var state=g.BpSlotCommitState;
       for(int i=0;i<backup.SurBans.Length;i++)g.CurrentSurBannedList[i]=backup.SurBans[i];
       for(int i=0;i<backup.HunBans.Length;i++)g.CurrentHunBannedList[i]=backup.HunBans[i];
       for(int i=0;i<backup.SurPicks.Length;i++)g.SurPlayerList[i].Character=backup.SurPicks[i];
       g.HunPlayer.Character=backup.HunPick;
       foreach(var slot in backup.Host.Slots)switch(slot.Region){
         case SmartBpRecognitionRegion.RightTop:state.SurvivorBans[slot.Index]=HostState(slot.State);break;
         case SmartBpRecognitionRegion.LeftTop:state.HunterBans[slot.Index]=HostState(slot.State);break;
         case SmartBpRecognitionRegion.LeftBottom:state.SurvivorPicks[slot.Index]=HostState(slot.State);break;
         case SmartBpRecognitionRegion.RightBottom:state.HunterPick=HostState(slot.State);break;
       }
       void Restore(IList<CoreCharacter?> target,CoreCharacter?[] old){if(target.Count!=old.Length)throw new InvalidOperationException("全局记录已改变结构");for(int i=0;i<old.Length;i++)target[i]=old[i];}
       Restore(g.SurTeam.GlobalBannedSurRecordList,backup.SurTeamRecordSur);Restore(g.SurTeam.GlobalBannedHunRecordList,backup.SurTeamRecordHun);
       Restore(g.HunTeam.GlobalBannedSurRecordList,backup.HunTeamRecordSur);Restore(g.HunTeam.GlobalBannedHunRecordList,backup.HunTeamRecordHun);
       g.SurTeam.UpdateGlobalBanFromRecord();g.HunTeam.UpdateGlobalBanFromRecord();characterTransitions.SynchronizeImmediately();Refresh();
    }
    Task<T> ForceOnOwnerAsync<T>(Func<Task<T>> action)
    {
       if(Root?.Host?.Dispatcher is not {} dispatcher)return action();
       var done=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
       dispatcher.Post(async()=>{try{done.TrySetResult(await action());}catch(Exception error){done.TrySetException(error);}});return done.Task;
    }
    async Task ApplyForceSync(BpForceSyncPlan plan,ForceBackup before,SmartBpEvidence evidence,bool record)
    {
       if(forceSyncBusy.Value||ocrBusy.Value||!IsOcrSourceCurrent()||!ReferenceEquals(smartBpEvidence,evidence)||!ForceContext(before)||RecordFingerprint(game)!=before.Records||!BpForceSyncPlanner.SameHost(plan.Before,CaptureForceHost())){
           forceSyncMessage.Value="预览已过期（比赛/引导/角色/证据有变化），未写入任何内容。请重新预览。";return;}
       forceSyncBusy.Value=true;ocrAutoApply.Value=false;forceUndo=null;var cancel=new CancellationTokenSource();forceSyncCancel=cancel;
       BpSyncHost expected=plan.Before;string records=before.Records;int applied=0;
       try{
       await characterTransitions.RunManualSyncAsync(()=>ForceOnOwnerAsync(async()=>{
       try{
         foreach(var operation in plan.Operations){
            cancel.Token.ThrowIfCancellationRequested();
            if(!ForceContext(before)||!BpForceSyncPlanner.SameHost(expected,CaptureForceHost())||RecordFingerprint(game)!=records)throw new InvalidOperationException("当前比赛状态已变化；已停止。");
            var projection=BpForceSyncPlanner.ProjectOperation(expected,operation);
            await ApplyOneForceOperation(operation,record);
            var actual=CaptureForceHost();
            if(!BpForceSyncPlanner.SameHost(projection,actual))throw new InvalidOperationException("宿主写入未达到预览预期；已停止。");
            expected=actual;records=RecordFingerprint(game);applied++;forceSyncMessage.Value=$"同步 {applied}/{plan.Operations.Count}";Refresh();
         }
         cancel.Token.ThrowIfCancellationRequested();
         if(plan.TargetGuidanceStep is {} target&&target!=expected.GuidanceStep){
           if(!ForceContext(before)||!BpForceSyncPlanner.SameHost(expected,CaptureForceHost())||RecordFingerprint(game)!=records)throw new InvalidOperationException("引导预览已过期。");
           await guidance.MoveToStepAsync(target,false);var actual=CaptureForceHost();
           if(!BpForceSyncPlanner.SameHost(expected with{GuidanceStep=target},actual))throw new InvalidOperationException("引导未移动到预览步骤；已停止。");
           expected=actual;
         }
         forceUndo=new(before,expected,records);forceSyncMessage.Value=$"已确认应用 {applied} 项，引导 {expected.GuidanceStep}；可撤销整批。";Refresh();
       }catch(Exception ex){
         if(ForceContext(before)&&BpForceSyncPlanner.SameHost(expected,CaptureForceHost())&&RecordFingerprint(game)==records){
           try{RestoreForceBackup(before);if(before.Host.GuidanceStarted&&guidance.GetRuntimeSnapshot().CurrentStepIndex!=before.Host.GuidanceStep)await guidance.MoveToStepAsync(before.Host.GuidanceStep,false);forceSyncMessage.Value="同步取消或失败，已撤销本批已应用变更："+ex.Message;}
           catch(Exception rollback){forceSyncMessage.Value="部分变更无法回退，保留当前实际状态，请核对："+rollback.Message;}
         }else forceSyncMessage.Value="检测到其他操作或对局变化，禁止覆写回退；请核对已应用项："+ex.Message;
         Refresh();
       }
       return true;
       }),cancel.Token);
       }catch(Exception e){forceSyncMessage.Value="同步队列已取消或停止："+e.Message;Refresh();}
       finally{forceSyncCancel=null;cancel.Dispose();forceSyncBusy.Value=false;}
    }
    async Task UndoForceSync()
    {
       if(forceSyncBusy.Value||forceUndo is not {} undo)return;
       if(!ForceContext(undo.Before)||!BpForceSyncPlanner.SameHost(undo.After,CaptureForceHost())||RecordFingerprint(game)!=undo.AfterRecords){Report("此后已有其他对局/引导/角色更改，禁止覆盖式撤销。");return;}
       try{RestoreForceBackup(undo.Before);if(undo.Before.Host.GuidanceStarted&&guidance.GetRuntimeSnapshot().CurrentStepIndex!=undo.Before.Host.GuidanceStep)await guidance.MoveToStepAsync(undo.Before.Host.GuidanceStep,false);
           forceUndo=null;forceSyncMessage.Value="已撤销上次整批强制同步。";Refresh();}
       catch(Exception ex){forceSyncMessage.Value="撤销失败，请核对："+ex.Message;}
    }
    async Task StartForceGuidance()
    {
      if(forceSyncBusy.Value||ocrBusy.Value)return;
      try{var result=await guidance.StartGuidance(false);if(!string.IsNullOrEmpty(result))Report(result);Refresh();}
      catch(Exception ex){Report(ex.Message);}
    }
    Node SmartBpForceSyncCard(){var busy=forceSyncBusy.Value;var canUndo=forceUndo is not null;return Card("强制同步 / 全量校准",TourTarget(Tx(forceSyncMessage.Value,"subtitle"),"SmartBpForceStatus"),
      Row(!guidance.GetRuntimeSnapshot().IsStarted?Btn("启动引导",()=>Confirm("启动当前对局引导","将按当前赛制初始化引导及禁用数量，再由你重新预览强制同步；不会切换比赛轮次。",()=>_ = StartForceGuidance())):Tx("引导已启动","subtitle")),
      Row(TourTarget(Btn(busy?"正在同步…":"生成强制同步预览",OpenForceSyncPreview,"btn btn-primary"),"SmartBpForcePreviewButton"),TourTarget(Btn("取消正在同步",()=>forceSyncCancel?.Cancel()),"SmartBpForceCancelButton"),Btn("撤销整批同步",()=>Confirm("撤销本批同步","仅在比赛状态尚未发生其他变化时恢复同步前的BP与引导状态。",()=>_ = UndoForceSync()))),Tx(canUndo?"可撤销已确认批次":"暂无可撤销批次","subtitle"));}
}
