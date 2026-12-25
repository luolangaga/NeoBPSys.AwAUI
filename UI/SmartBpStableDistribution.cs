using NeoBPSys.AwAUI.Ocr;
using CoreAction=neo_bpsys_wpf.Core.Enums.GameAction;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    async Task ApplyStableDistributionAsync(SmartBpEvidence evidence,long sequence,CancellationToken token)
    {
        if(token.IsCancellationRequested||!ocrAutoApply.Value||!IsOcrSourceCurrent())return;
        var guidanceSnapshot=guidance.GetRuntimeSnapshot();
        if(guidanceSnapshot.IsStarted&&guidanceSnapshot.CurrentAction!=CoreAction.DistributeChara)return;
        var before=CaptureForceBackup();
        var plan=BpStableDistributionTracker.Plan(before.Host,evidence,sequence,CanonicalImage);
        if(plan is null||plan.Operations.Count==0)return;
        var expected=before.Host;string records=before.Records;
        foreach(var operation in plan.Operations)
        {
            if(token.IsCancellationRequested||!ocrAutoApply.Value||!IsOcrSourceCurrent()||!ForceContext(before)||!BpForceSyncPlanner.SameHost(expected,CaptureForceHost())||RecordFingerprint(game)!=records)break;
            var projected=BpForceSyncPlanner.ProjectOperation(expected,operation);
            await selection.SwapSurvivorsAsync(operation.OtherIndex!.Value,operation.Index,true);
            var actual=CaptureForceHost();
            if(!BpForceSyncPlanner.SameHost(projected,actual)){ocrAutoApply.Value=false;Report("识别分配状态有变化，已停止自动应用。");return;}
            expected=actual;records=RecordFingerprint(game);
        }
        if(!BpForceSyncPlanner.SameHost(expected,before.Host)){
            var after=expected;var afterRecords=records;
            ocrUndo.Push(()=>{if(ForceContext(before)&&BpForceSyncPlanner.SameHost(after,CaptureForceHost())&&RecordFingerprint(game)==afterRecords)RestoreForceBackup(before);});
            Refresh();
        }
    }
    async Task<int> ProcessStableObservationAsync(BpAutomaticObservationSession session,SmartBpEvidence evidence,long sequence,CancellationToken token)
    {
        if(token.IsCancellationRequested||!IsOcrSourceCurrent()){session.Reset();return 0;}
        var observed=session.Observe(evidence,ocrAutoApply.Value);
        foreach(var operation in observed.Operations)
        {
            if(token.IsCancellationRequested||!ocrAutoApply.Value)break;
            try{await ApplyStableBpOperation(operation);}
            catch(Exception ex){ocrAutoApply.Value=false;Report("自动BP写入已停止："+ex.Message);break;}
        }
        if(observed.Distribution!=null&&!token.IsCancellationRequested&&ocrAutoApply.Value)
            await ApplyStableDistributionAsync(observed.Distribution,sequence,token);
        return observed.Operations.Count;
    }
}