using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
using CoreAction=neo_bpsys_wpf.Core.Enums.GameAction;
using CoreCommit=neo_bpsys_wpf.Core.Models.BpSlotCommitState;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    BpHistoricalFrameReview? bpHistory;
    readonly State<BpCatchUpReview?> bpCatchUpState=new((BpCatchUpReview?)null);
    BpCatchUpReview? bpCatchUp{get=>bpCatchUpState.Value;set=>bpCatchUpState.Value=value;}
    readonly OcrTextDraft ocrSamplingMilliseconds=new("1500"),ocrHistoryStepLimit=new("8");
    int OcrSamplingInterval()=>int.TryParse(ocrSamplingMilliseconds.Value,out var ms)?Math.Clamp(ms,500,5000):1500;
    int OcrHistorySteps()=>int.TryParse(ocrHistoryStepLimit.Value,out var steps)?Math.Clamp(steps,0,20):8;
    readonly State<bool> ocrCatchUpEnabled=new(false),ocrGuidanceSync=new(false);
    readonly State<string> ocrHistoryStatus=new("历史帧保留在本地内存，最多16帧/32MB。");
    bool ocrReviewBusy;
    static SmartBpRecognitionRegion? MapOcrWorkflow(CoreAction action)=>action switch
    {
        CoreAction.BanHun=>SmartBpRecognitionRegion.LeftTop,CoreAction.BanSur=>SmartBpRecognitionRegion.RightTop,
        CoreAction.PickSur=>SmartBpRecognitionRegion.LeftBottom,CoreAction.PickHun=>SmartBpRecognitionRegion.RightBottom,_=>null
    };
    bool IsPendingOcrSlot(SmartBpRecognitionRegion region,int index)
    {
        var state=game.BpSlotCommitState;
        return region switch{
          SmartBpRecognitionRegion.LeftTop=>index>=0&&index<state.HunterBans.Length&&state.HunterBans[index]==CoreCommit.Pending,
          SmartBpRecognitionRegion.RightTop=>index>=0&&index<state.SurvivorBans.Length&&state.SurvivorBans[index]==CoreCommit.Pending,
          SmartBpRecognitionRegion.LeftBottom=>index>=0&&index<state.SurvivorPicks.Length&&state.SurvivorPicks[index]==CoreCommit.Pending,
          SmartBpRecognitionRegion.RightBottom=>index==0&&state.HunterPick==CoreCommit.Pending,_=>false};
    }
    async Task RefreshHistoricalReview(long sequence,CancellationToken token,long? automaticMinimumSequence=null)
    {
        if(bpHistory==null||!IsOcrSourceCurrent()||ocrReviewBusy)return;
        ocrReviewBusy=true;
        try{
          var snapshot=guidance.GetRuntimeSnapshot();
          if(!snapshot.IsStarted){bpCatchUp=null;ocrHistoryStatus.Value="未启动对局引导，历史帧仅供人工回看。";return;}
          var workflow=snapshot.Workflow.Where(s=>MapOcrWorkflow(s.Action)!=null)
             .Select(s=>new BpWorkflowStep(s.StepIndex,MapOcrWorkflow(s.Action)!.Value,s.Action==CoreAction.PickHun?new[]{0}:s.Indexes)).ToArray();
          var review=bpHistory.Review(workflow,snapshot.CurrentStepIndex,sequence,IsPendingOcrSlot,OcrHistorySteps());
          bpCatchUp=review;ocrHistoryStatus.Value=$"建议引导步骤 {review.TargetStep?.ToString()??"—"}，可补历史候选 {review.Candidates.Count} 项";
          // Full history remains reviewable and manually confirmable; automation must use fresh epoch evidence only.
          var automaticReview=automaticMinimumSequence is {} minimum&&(ocrCatchUpEnabled.Value||ocrGuidanceSync.Value)&&ocrAutoApply.Value&&!token.IsCancellationRequested
             ?bpHistory.Review(workflow,snapshot.CurrentStepIndex,sequence,IsPendingOcrSlot,OcrHistorySteps(),minimum):null;
          if(ocrCatchUpEnabled.Value&&automaticReview!=null)
             foreach(var candidate in automaticReview.Candidates){
                token.ThrowIfCancellationRequested();if(!IsOcrSourceCurrent())return;
                await ApplyStableBpOperation(candidate.Operation);
             }
          // Only move the host guidance step, never the match progress or scores; only after all
          // preceding business slots are committed. Explicitly opt-in and don't trigger page navigation.
          if(ocrGuidanceSync.Value&&ocrAutoApply.Value&&automaticReview?.TargetStep is {} target&&target>snapshot.CurrentStepIndex
               &&workflow.Where(s=>s.StepIndex<target).All(s=>s.Slots.All(i=>!IsPendingOcrSlot(s.Region,i)))&&IsOcrSourceCurrent()&&!token.IsCancellationRequested)
          {
             var result=await guidance.MoveToStepAsync(target,false);
             if(!string.IsNullOrWhiteSpace(result))ocrHistoryStatus.Value=result;
          }
        }finally{ocrReviewBusy=false;}
    }
    async Task RerunArchivedFrame(BpHistoricalFrame frame)
    {
      if(ocrBusy.Value||forceSyncBusy.Value||frame.Raw is not {} pixels){Report("该历史帧像素已释放，或正在识别。");return;}
      string models=ocrModelFolder.Value,lang=ocrLanguages.Value,lib=ocrLibraryPath.Value;var providerChoice=CaptureOcrProviderChoice();var layout=SmartBpRegionProfileCodec.Clone(ocrLayoutProfile);
      var cancellation=new CancellationTokenSource();bpCancellation=cancellation;ocrBusy.Value=true;
      try{var evidence=await Task.Run(async()=>{using var engine=CreateSelectedOcrEngine(models,lang,lib,providerChoice);return await new SmartBpNativeService(engine,layout:layout).RecognizeBpAsync(pixels,token:cancellation.Token);},cancellation.Token);
         Root?.Host?.Dispatcher?.Post(()=>{if(!ReferenceEquals(bpCancellation,cancellation)||cancellation.IsCancellationRequested||page.Peek()!="smartbp")return;ShowModal(()=>Box("column",Tx($"历史帧 #{frame.Sequence} · 重新真实识别","heading"),
            Tx("使用当前区域配置重新识别旧帧，仅对比；不修改当前对局。","subtitle"),
            Tx($"原阶段 {frame.Evidence.Phase} → 再识别阶段 {evidence.Phase}"),
            new Image{Source=ImageSource.FromBytes(OcrFramePreview.Encode(pixels)),Style="width:550px;height:290px;object-fit:contain;"},
            Box("column",evidence.Regions.Select(k=>(Node)Card(BpRegionLabel(k.Key),Tx(evidence.Text[k.Key].FullText))).ToArray()),Btn("返回历史回看",()=>ReviewArchivedFrame(frame))));});
      }catch(OperationCanceledException){}
      catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>{if(ReferenceEquals(bpCancellation,cancellation))Report(ex.Message);});}
      finally{Root?.Host?.Dispatcher?.Post(()=>{if(ReferenceEquals(bpCancellation,cancellation)){bpCancellation=null;ocrBusy.Value=false;}cancellation.Dispose();});}
    }
    void ReviewArchivedFrame(BpHistoricalFrame frame)
    {
        if(!IsOcrSourceCurrent()){Report("对局已变更，旧的历史帧只供查看。");}
        var memoryPreview=frame.Raw is {} image?ImageSource.FromBytes(OcrFramePreview.Encode(image)):null;
        ShowModal(()=>Box("column",Tx($"历史序号 {frame.Sequence} · {frame.Captured:HH:mm:ss} · {frame.Evidence.Phase}","heading"),
            Tx("历史帧仅供核对。不会覆盖当前已提交的比赛状态。","subtitle"),
            memoryPreview!=null?new Image{Source=memoryPreview,Style="width:560px;height:310px;object-fit:contain;"}:Tx("该历史帧原始像素已按缓存上限释放。","subtitle"),
            Box("column",frame.Evidence.Regions.Select(e=>(Node)Card(BpRegionLabel(e.Key),
                Tx(string.Join(" / ",(e.Value.Result.PickedHun is {} h?new[]{h}:e.Value.Result.Slots.ToArray()).Select(x=>x.CharacterName))),
                Tx(frame.Evidence.Text.TryGetValue(e.Key,out var raw)?raw.FullText:"","subtitle"))).ToArray()),
            Row(frame.Raw!=null?Btn("重新真实识别该历史帧",()=>_ = RerunArchivedFrame(frame)):Tx("无原始像素可重识别"),Btn("关闭",CloseModal))));
    }
    async Task ExportOcrBusinessSnapshot()
    {
      if(smartBpEvidence is not {} evidence){Report("暂无识别快照");return;}
      try{var target=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="导出原版兼容识别快照（不含像素）"});
        if(!target.IsOk||target.Value?.Path is not {} dir)return;
        var text=SmartBpBusinessStateFormatter.Serialize(SmartBpBusinessStateFormatter.FromEvidence(evidence));
        var path=Path.Combine(dir,"SmartBP-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]+".json");
        await using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write);await using var writer=new StreamWriter(stream);await writer.WriteAsync(text);Report("已导出 "+path);
      }catch(Exception e){Report(e.Message);}
    }
    async Task ImportOcrBusinessSnapshot()
    {
      try{var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="打开原版识别快照 JSON（仅供查看）",AllowMultiple=false});
        if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;
        var i=new FileInfo(path);if(i.Length>128*1024)throw new InvalidDataException("快照文件过大");
        var state=SmartBpBusinessStateParser.Parse(await File.ReadAllTextAsync(path));var text=SmartBpBusinessStateFormatter.Format(state,SmartBpOcrTextResolver.FromEmbeddedCatalog());
        ShowModal(()=>Box("column",Tx("识别快照回看","heading"),Tx("导入的快照没有现场证据，不会自动应用到对局。","subtitle"),Tx(text),Btn("关闭",CloseModal)));
      }catch(Exception e){Report(e.Message);}
    }
    Node SmartBpHistoryCard()
    {
        _=smartBpHistoryRevision.Value;var frames=bpHistory?.Snapshot()??[];
        var review=bpCatchUp;
        var nodes=new List<Node>{
          Tx(ocrHistoryStatus.Value,"subtitle"),
          Row(Tx("采样间隔 ms（500–5000）"),TourTarget(Field(ocrSamplingMilliseconds.Value,s=>ocrSamplingMilliseconds.Value=s,"width:90px;"),"SmartBpInputSampling"),Tx("回溯步骤（0–20）"),TourTarget(Field(ocrHistoryStepLimit.Value,s=>ocrHistoryStepLimit.Value=s,"width:70px;"),"SmartBpInputHistorySteps")),
          Row(Btn("导出识别快照",()=>_ = ExportOcrBusinessSnapshot()),Btn("导入快照查看",()=>_ = ImportOcrBusinessSnapshot())),
          Row(Btn(ocrCatchUpEnabled.Value?"历史补帧：已启用":"启用历史补帧",()=>{if(ocrCatchUpEnabled.Value){ocrCatchUpEnabled.Value=false;return;}Confirm("启用历史补帧","仅从同一对局真正采集的连续三帧可信证据，补前序仍未提交空槽。当前帧明确角色或空位、所有已提交状态保持不动。",()=>ocrCatchUpEnabled.Value=true);}),
              Btn(ocrGuidanceSync.Value?"引导同步：已启用":"启用引导同步",()=>{if(ocrGuidanceSync.Value){ocrGuidanceSync.Value=false;return;}Confirm("启用引导同步","只有前序业务步骤全部提交且已确认阶段时，才同步引导步骤。不自动改变比赛进程，不跳页面。",()=>ocrGuidanceSync.Value=true);})),
        };
        if(review is {} result&&result.Candidates.Count>0)nodes.Add(Box("column",result.Candidates.Select(c=>(Node)Row(Tx($"{BpRegionLabel(c.Operation.Region)} · #{c.Operation.Index+1} · {c.Operation.Character}"),
            Btn("人工核对后补填",()=>Confirm("历史补帧核对",$"历史序号 {c.FirstFrame}–{c.LastFrame}。确认此角色且该槽仍未提交？",()=>{
                if(!ReferenceEquals(result,bpCatchUp)||!IsOcrSourceCurrent()||!IsPendingOcrSlot(c.Operation.Region,c.Operation.Index)){Report("对局或槽位已变化，拒绝旧帧覆盖");return;}
                bool previous=ocrAutoApply.Value;ocrAutoApply.Value=true;
                _=ApplyHistoricalConfirmed(c.Operation,previous);
            })))).ToArray()));
        if(frames.Count>0)nodes.Add(Box("column",frames.Reverse().Take(8).Select(f=>(Node)Btn($"#{f.Sequence} {f.Captured:HH:mm:ss} · {f.Evidence.Phase}",()=>ReviewArchivedFrame(f))).ToArray()));
        return Card("历史帧与引导补帧",nodes.ToArray());
    }
    async Task ApplyHistoricalConfirmed(BpStableOperation operation,bool restore)
    {try{await ApplyStableBpOperation(operation);}catch(Exception error){Report(error.Message);}finally{ocrAutoApply.Value=restore;}}
}
