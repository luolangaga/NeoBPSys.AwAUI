using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
using neo_bpsys_wpf.Core.Services;
using CoreCamp=neo_bpsys_wpf.Core.Enums.Camp;
using CoreCommit=neo_bpsys_wpf.Core.Models.BpSlotCommitState;
using CoreProgress=neo_bpsys_wpf.Core.Enums.GameProgress;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    sealed class OcrTextDraft(string value){public string Value{get;set;}=value;}
    readonly OcrTextDraft ocrModelFolder=new(Path.Combine(AppContext.BaseDirectory,"OcrRuntime","tessdata")),ocrLibraryPath=new(Path.Combine(AppContext.BaseDirectory,"OcrRuntime","win-x64","tesseract50.dll")),ocrLanguages=new("chi_sim+eng"),ocrImagePath=new("");
    readonly State<string> ocrStatus=new("选择明确的本地比赛图片后开始。");
    readonly State<bool> ocrBusy=new(false);
    readonly State<SmartBpEvidence?> smartBpEvidenceState=new((SmartBpEvidence?)null);
    SmartBpEvidence? smartBpEvidence{get=>smartBpEvidenceState.Value;set=>smartBpEvidenceState.Value=value;}
    readonly State<int> smartBpHistoryRevision=new(0);
    object? ocrSourceGame;
    CoreProgress ocrSourceProgress;
    object? ocrSourceSurTeam,ocrSourceHunTeam;
    bool IsOcrSourceCurrent()=>ReferenceEquals(ocrSourceGame,game)&&ocrSourceProgress==game.GameProgress&&ReferenceEquals(ocrSourceSurTeam,game.SurTeam)&&ReferenceEquals(ocrSourceHunTeam,game.HunTeam);
    CancellationTokenSource? bpCancellation;
    // All UI/force/history/stop assignments share this reactive switch; mode edges are not inferred from sampled frames.
    sealed class OcrAutoApplySwitch
    {
        readonly State<bool> state=new(false);
        public BpAutomaticObservationSession Session{get;}=new();
        public bool Value{get=>state.Value;set{if(state.Peek()==value)return;Session.SetEnabled(value);state.Value=value;}}
        public bool Peek()=>state.Peek();
    }
    readonly OcrAutoApplySwitch ocrAutoApply=new();
    readonly State<bool> ocrUseWgc=new(true);
    readonly State<string> ocrGateText=new("");
    readonly Stack<Action> ocrUndo=new();
    // Only initial pending slots may be automated; committed empty/characters and global records remain authoritative.
    async Task ApplyStableBpOperation(BpStableOperation operation)
    {
        if(!ocrAutoApply.Value||!IsOcrSourceCurrent())return;
        var region=operation.Region;int index=operation.Index;
        if(region==SmartBpRecognitionRegion.LeftBottom&&operation.Phase is ("求生者选择角色中" or "求生者选择天赋中")){
           if(string.IsNullOrWhiteSpace(operation.PlayerId)){Report("角色分配需确认玩家身份，不按画面槽位自动套用。");return;}
           var id=SmartBpOcrTextResolver.NormalizeForMatch(operation.PlayerId);
           var matches=game.SurPlayerList.Select((p,i)=>(p,i)).Where(x=>SmartBpOcrTextResolver.NormalizeForMatch(x.p.Member.Name)==id).ToArray();
           if(matches.Length!=1)return;index=matches[0].i;
        }
        var camp=region is SmartBpRecognitionRegion.LeftTop or SmartBpRecognitionRegion.RightBottom?CoreCamp.Hun:CoreCamp.Sur;
        var resolved=selection.ResolveCharacterDetailed(operation.Character,camp);
        if(!resolved.IsAutoApplySafe||resolved.Score<.90||resolved.Character is not {} character)return;
        var currentGame=game;
        var bans=camp==CoreCamp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;
        var global=camp==CoreCamp.Sur?game.SurTeam.GlobalBannedSurList:game.HunTeam.GlobalBannedHunList;
        if(HasCharacter(global,character))return;
        if(region is SmartBpRecognitionRegion.LeftTop or SmartBpRecognitionRegion.RightTop)
        {
            var states=camp==CoreCamp.Sur?game.BpSlotCommitState.SurvivorBans:game.BpSlotCommitState.HunterBans;
            if(index<0||index>=bans.Count||index>=states.Length||!PortableSmartBpSlotPolicy.CanApplyPending(bans[index],states[index])||HasCharacter(bans,character))return;
            await selection.BanCharacterAsync(camp,index,character,false);
            if(!ReferenceEquals(game,currentGame)||!ReferenceEquals(bans[index],character))return;
            Refresh();ocrUndo.Push(()=>{if(ReferenceEquals(game,currentGame)&&ReferenceEquals(bans[index],character)&&states[index]==CoreCommit.CommittedCharacter){bans[index]=null;states[index]=CoreCommit.Pending;Refresh();}});
            return;
        }
        if(HasCharacter(bans,character))return;
        if(camp==CoreCamp.Sur)
        {
            if(index<0||index>=game.SurPlayerList.Count||game.BpSlotCommitState.SurvivorPicks[index]!=CoreCommit.Pending||game.SurPlayerList.Any(p=>p.Character?.ImageFileName==character.ImageFileName))return;
            var player=game.SurPlayerList[index];if(!PortableSmartBpSlotPolicy.CanApplyPending(player.Character,game.BpSlotCommitState.SurvivorPicks[index]))return;
            var states=game.BpSlotCommitState.SurvivorPicks;
            var records=game.SurTeam.GlobalBannedSurRecordList;int recordIndex=(int)game.GameProgress/2*4+index;
            bool recorded=recordGlobal.Value&&(int)game.GameProgress>=0&&(int)game.GameProgress<(int)CoreProgress.Game4FirstHalf&&recordIndex<records.Count;
            var previous=recorded?records[recordIndex]:null;
            await selection.SelectSurvivorAsync(index,character,true,recordGlobal.Value);
            if(!ReferenceEquals(game,currentGame)||!ReferenceEquals(player.Character,character))return;
            Refresh();ocrUndo.Push(()=>{if(ReferenceEquals(game,currentGame)&&ReferenceEquals(player.Character,character)&&states[index]==CoreCommit.CommittedCharacter){player.Character=null;states[index]=CoreCommit.Pending;if(recorded&&ReferenceEquals(records[recordIndex],character)){records[recordIndex]=previous;game.SurTeam.UpdateGlobalBanFromRecord();game.HunTeam.UpdateGlobalBanFromRecord();}Refresh();}});
        }
        else
        {
            if(!PortableSmartBpSlotPolicy.CanApplyPending(game.HunPlayer.Character,game.BpSlotCommitState.HunterPick))return;
            var player=game.HunPlayer;var state=game.BpSlotCommitState;
            var records=game.HunTeam.GlobalBannedHunRecordList;int recordIndex=(int)game.GameProgress/2;
            bool recorded=recordGlobal.Value&&(int)game.GameProgress>=0&&(int)game.GameProgress<(int)CoreProgress.Game4FirstHalf&&recordIndex<records.Count;
            var previous=recorded?records[recordIndex]:null;
            await selection.SelectHunterAsync(character,true,recordGlobal.Value);
            if(!ReferenceEquals(game,currentGame)||!ReferenceEquals(player.Character,character))return;
            Refresh();ocrUndo.Push(()=>{if(ReferenceEquals(game,currentGame)&&ReferenceEquals(player.Character,character)&&state.HunterPick==CoreCommit.CommittedCharacter){player.Character=null;state.HunterPick=CoreCommit.Pending;if(recorded&&ReferenceEquals(records[recordIndex],character)){records[recordIndex]=previous;game.SurTeam.UpdateGlobalBanFromRecord();game.HunTeam.UpdateGlobalBanFromRecord();}Refresh();}});
        }
    }
    void UndoLastOcr()
    {
        if(ocrUndo.TryPop(out var revert)){ocrAutoApply.Value=false;bpCancellation?.Cancel();revert();characterTransitions.SynchronizeImmediately();Refresh();}
    }
    WindowCaptureTarget? selectedGameWindow;
    readonly State<string> selectedWindowName=new("未选择窗口");
    void ChooseGameWindow()
    {
        if(OriginalTourActive){Report("教程不会采集真实游戏窗口；可查看原控件说明");return;}
        if(previewCaptureRunning.Value||ocrBusy.Value||forceSyncBusy.Value){Report("请先停止当前采集/识别再切换窗口。");return;}
        if(!OperatingSystem.IsWindows()){Report("当前平台不支持窗口捕获");return;}
        var choices=ExplicitWindowFrameSource.EnumerateVisibleWindows();
        ShowModal(()=>Box("column",Tx("仅选择正在导播的游戏窗口","heading"),
            Tx("不会捕获其他窗口或整个桌面。仅开始后才采集所选窗口。","subtitle"),
            Box("column",choices.Select(w=>(Node)Btn(w.DisplayName,()=>{selectedGameWindow=w;selectedWindowName.Value=w.DisplayName;lastOcrCaptureFrame=null;previewCaptureStatus.Value="已选择窗口，等待采集";CloseModal();})).ToArray()),
            Btn("取消",CloseModal)));
    }
    static ulong FrameFingerprint(OcrFrame frame)
    {
        Span<byte> hash=stackalloc byte[32];
        System.Security.Cryptography.SHA256.HashData(frame.Gray,hash);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(hash) ^ ((ulong)(uint)frame.Width<<32) ^ (uint)frame.Height;
    }
    async Task StartContinuousBp()
    {
        if(OriginalTourActive){Report("教程不会采集真实游戏窗口；可查看原控件说明");return;}
        if(forceSyncBusy.Value||ocrBusy.Value||previewCaptureRunning.Value)return;
        if(selectedGameWindow is not {} window){Report("请先明确选择游戏窗口。");return;}
        var cancellation=new CancellationTokenSource();bpCancellation=cancellation;ocrBusy.Value=true;var automaticSession=ocrAutoApply.Session;automaticSession.Reset();
        int samplingInterval=OcrSamplingInterval();bool useWgc=ocrUseWgc.Value;var sourceGame=game;var sourceProgress=game.GameProgress;var surTeam=game.SurTeam;var hunTeam=game.HunTeam;var layout=SmartBpRegionProfileCodec.Clone(ocrLayoutProfile);ocrUndo.Clear();bpHistory=new BpHistoricalFrameReview();bpCatchUp=null;smartBpHistoryRevision.Value++;var history=bpHistory;string models=ocrModelFolder.Value,lang=ocrLanguages.Value,lib=ocrLibraryPath.Value;var providerChoice=CaptureOcrProviderChoice();
        ocrStatus.Value="正在监视选定窗口；识别结果等待核对。";
        smartBpEvidence=null;
        try{
            await Task.Run(async()=>{
                using var engine=CreateSelectedOcrEngine(models,lang,lib,providerChoice);var service=new SmartBpNativeService(engine,layout:layout);
                using var wgcSource=useWgc?new WgcSelectedWindowFrameSource(window):null;
                ISelectedFrameSource source=wgcSource is null?new ExplicitWindowFrameSource(window):wgcSource;ulong? previous=null;SmartBpEvidence? cached=null;
                while(!cancellation.IsCancellationRequested)
                {
                    long observationEpoch=automaticSession.Epoch;OcrFrame frame;
                    try{frame=await source.CaptureSelectedAsync(cancellation.Token);}
                    catch(NoFreshWgcFrameException){await Task.Delay(500,cancellation.Token);continue;}
                    ulong hash=FrameFingerprint(frame);
                    bool changed=previous!=hash||cached is null;
                    if(changed){cached=await service.RecognizeBpAsync(frame,token:cancellation.Token);previous=hash;}
                    var evidence=cached!;
                    // Each capture is a new observation, even when pixel fingerprint matches a previously OCR'd frame.
                    var gate=BpStableEvidenceTracker.Classify(evidence);var frameSequence=history.Add(frame,evidence,DateTimeOffset.UtcNow);
                    bool shouldStop=await ForceOnOwnerAsync(async()=>{
                        if(cancellation.IsCancellationRequested||!ReferenceEquals(bpCancellation,cancellation))return false;
                        UpdateCaptureFrame(frame);
                        if(!ReferenceEquals(game,sourceGame)||game.GameProgress!=sourceProgress||!ReferenceEquals(game.SurTeam,surTeam)||!ReferenceEquals(game.HunTeam,hunTeam)){
                            ocrAutoApply.Value=false;cancellation.Cancel();ocrStatus.Value="对局或队伍已变更，持续识别已停止。";return false;}
                        smartBpEvidence=evidence;ocrSourceGame=sourceGame;ocrSourceProgress=sourceProgress;ocrSourceSurTeam=surTeam;ocrSourceHunTeam=hunTeam;
                        ocrGateText.Value=gate.Kind+" · "+(gate.EligibleRegion is {} r?BpRegionLabel(r):"禁止自动写入");
                        int operationCount=0;
                        // OCR may finish after Stop/Start, or after a disable/re-enable while a capture was in flight.
                        // Keep the evidence for the operator, but never consume or publish old observations.
                        bool accepted=automaticSession.TryAcceptFrame(observationEpoch,frameSequence);
                        using var epochWork=CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token,automaticSession.EpochToken);
                        if(accepted)
                            operationCount=await ProcessStableObservationAsync(automaticSession,evidence,frameSequence,epochWork.Token);
                        try{await RefreshHistoricalReview(frameSequence,epochWork.Token,accepted&&automaticSession.IsCurrent(observationEpoch)?automaticSession.FirstAutomaticSequence:null);}catch(OperationCanceledException){}catch(Exception ex){Report("历史补帧暂停："+ex.Message);}
                        if(changed||operationCount>0)ocrStatus.Value="持续识别："+DateTime.Now.ToString("HH:mm:ss");
                        smartBpHistoryRevision.Value++;
                        if(gate.Stop&&automaticSession.IsCurrent(observationEpoch)){
                            ocrStatus.Value="已进入游戏阶段，已自动停止 BP 识别。";ocrAutoApply.Value=false;return true;
                        }
                        return false;
                    }).WaitAsync(cancellation.Token);
                    if(shouldStop)break;
                    await Task.Delay(samplingInterval,cancellation.Token);
                }
            },cancellation.Token);
        }catch(OperationCanceledException){Root?.Host?.Dispatcher?.Post(()=>ocrStatus.Value="持续识别已停止。");}
        catch(Exception e){Root?.Host?.Dispatcher?.Post(()=>ocrStatus.Value="窗口识别已停止："+e.Message);}
        finally{Root?.Host?.Dispatcher?.Post(()=>{if(ReferenceEquals(bpCancellation,cancellation)){bpCancellation=null;ocrBusy.Value=false;ocrAutoApply.Value=false;}cancellation.Dispose();});}
    }
    async Task PickOcrModelFolder()
    {
        var result=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="选择已安装的 Tesseract tessdata 模型目录"});
        if(result.IsOk&&result.Value?.Path is {} p){ocrModelFolder.Value=p;Refresh();}
    }
    async Task PickOcrImage()
    {
        var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择当前比赛画面的 PNG/BMP 文件",AllowMultiple=false});
        if(result.IsOk&&result.Value?.FirstOrDefault()?.Path is {} p){ocrImagePath.Value=p;smartBpEvidence=null;ocrStatus.Value="已选择图片。";Refresh();}
    }
    async Task<PostGameRecognition> RecognizePostGameSelectedAsync(string path,CancellationToken token)
    {
        string models=ocrModelFolder.Value,lang=ocrLanguages.Value,lib=ocrLibraryPath.Value;var providerChoice=CaptureOcrProviderChoice();
        return await Task.Run(async()=>{using var engine=CreateSelectedOcrEngine(models,lang,lib,providerChoice,postGame:true);
            return await new SmartBpNativeService(engine).RecognizePostGameAsync(new ExplicitFileFrameSource(path),token);
        },token);
    }
    async Task StartBpOcr()
    {
        if(OriginalTourActive){Report("教程不会采集真实游戏窗口；可查看原控件说明");return;}
        if(forceSyncBusy.Value||ocrBusy.Value||previewCaptureRunning.Value)return;
        if(string.IsNullOrWhiteSpace(ocrImagePath.Value)){Report("请选择需要识别的本地 PNG/BMP 图像。");return;}
        var cancellation=new CancellationTokenSource();bpCancellation=cancellation;ocrBusy.Value=true;
        var sourceGame=game;var sourceProgress=game.GameProgress;var surTeam=game.SurTeam;var hunTeam=game.HunTeam;var layout=SmartBpRegionProfileCodec.Clone(ocrLayoutProfile);string path=ocrImagePath.Value,models=ocrModelFolder.Value,lang=ocrLanguages.Value,lib=ocrLibraryPath.Value;var providerChoice=CaptureOcrProviderChoice();
        smartBpEvidence=null;ocrStatus.Value="正在本地识别，等待真实 OCR 结果…";
        try{
            var evidence=await Task.Run(async()=>{using var engine=CreateSelectedOcrEngine(models,lang,lib,providerChoice);
                return await new SmartBpNativeService(engine,layout:layout).RecognizeBpAsync(new ExplicitFileFrameSource(path),token:cancellation.Token);
            },cancellation.Token);
            Root?.Host?.Dispatcher?.Post(()=>{if(cancellation.IsCancellationRequested)return;
                smartBpEvidence=evidence;ocrSourceGame=sourceGame;ocrSourceProgress=sourceProgress;ocrSourceSurTeam=surTeam;ocrSourceHunTeam=hunTeam;ocrStatus.Value="识别完成。只有明确检测的候选项可由导播确认后写入。";Refresh();
            });
        }catch(OperationCanceledException){Root?.Host?.Dispatcher?.Post(()=>ocrStatus.Value="已停止识别。");}
        catch(Exception e){Root?.Host?.Dispatcher?.Post(()=>ocrStatus.Value="识别失败："+e.Message);}
        finally{Root?.Host?.Dispatcher?.Post(()=>{if(ReferenceEquals(bpCancellation,cancellation)){bpCancellation=null;ocrBusy.Value=false;ocrAutoApply.Value=false;}cancellation.Dispose();});}
    }
    static string BpRegionLabel(SmartBpRecognitionRegion r)=>r switch{
        SmartBpRecognitionRegion.LeftTop=>"禁用监管者",SmartBpRecognitionRegion.RightTop=>"禁用求生者",
        SmartBpRecognitionRegion.LeftBottom=>"求生者选择",SmartBpRecognitionRegion.RightBottom=>"监管者选择",
        SmartBpRecognitionRegion.PhaseTop=>"阶段标题",SmartBpRecognitionRegion.TopCenterStatus=>"顶部进程",_=>"全局状态"};
    void ConfirmBpSlot(SmartBpRecognitionRegion region,SmartBpRecognizedPlayerCharacterSlot slot)
    {
        if(!IsOcrSourceCurrent()){Report("对局已变化，请重新识别");return;}
        if(slot.SlotState!=SmartBpRecognizedSlotState.Selected)return;
        var camp=region is SmartBpRecognitionRegion.LeftTop or SmartBpRecognitionRegion.RightBottom?CoreCamp.Hun:CoreCamp.Sur;
        int targetIndex=slot.Index;var sourceEvidence=smartBpEvidence;
        if(region==SmartBpRecognitionRegion.LeftBottom&&sourceEvidence?.Phase is ("求生者选择角色中" or "求生者选择天赋中")){
           if(string.IsNullOrWhiteSpace(slot.PlayerId)){Report("分配阶段需明确玩家 ID，否则请打开选角页面人工核对。");return;}
           string id=SmartBpOcrTextResolver.NormalizeForMatch(slot.PlayerId);
           var matches=game.SurPlayerList.Select((p,i)=>(p,i)).Where(x=>SmartBpOcrTextResolver.NormalizeForMatch(x.p.Member.Name)==id).ToArray();
           if(matches.Length!=1){Report("玩家身份不唯一，未应用。");return;}targetIndex=matches[0].i;
        }
        var character=selection.ResolveCharacter(slot.CharacterName,camp);
        if(character is null){Report("当前角色库无法匹配 "+slot.CharacterName);return;}
        Confirm("确认 BP 识别", $"{BpRegionLabel(region)} · 槽位 {targetIndex+1} · {character.Name}",()=>{
            if(!IsOcrSourceCurrent()||!ReferenceEquals(sourceEvidence,smartBpEvidence)){Report("对局或当前识别证据已变化，未写入");return;}
            if(region is SmartBpRecognitionRegion.LeftTop or SmartBpRecognitionRegion.RightTop)BanCommit(camp,targetIndex,character);
            else if(camp==CoreCamp.Hun||targetIndex>=0&&targetIndex<game.SurPlayerList.Count)PickCommit(camp,targetIndex,character);
        });
    }
    Node SmartBpPage()
    {
        _=revision.Value;
        var nodes=new List<Node>{
            Tx("SmartBP 智能识别","heading"),
            TourTarget(Card("本地 OCR 引擎",Tx("Tesseract 原生 C API · Native AOT 兼容 · 不上传图片","subtitle"),
                Row(TourTarget(Field(ocrModelFolder.Value,s=>ocrModelFolder.Value=s,"width:320px;"),"SmartBpInputModelFolder"),Btn("选择模型目录",()=>_ = PickOcrModelFolder())),
                Tx("可信本地原生运行库 DLL 的绝对路径（Windows 需要配置；不要选择陌生 DLL）","subtitle"),
                TourTarget(Field(ocrLibraryPath.Value,s=>ocrLibraryPath.Value=s,"width:100%;"),"SmartBpInputLibrary"),
                Row(Tx("语言模型"),TourTarget(Field(ocrLanguages.Value,s=>ocrLanguages.Value=s,"width:200px;"),"SmartBpInputLanguages")),SmartBpRapidProviderControls()),"SmartBpOcrModelManagementCard"),
            Card("识别画面",Tx("使用原版 16:9 SmartBP 七区域坐标；当前入口为显式本地图片。","subtitle"),
                Row(TourTarget(Field(ocrImagePath.Value,s=>{ocrImagePath.Value=s;smartBpEvidence=null;},"width:320px;"),"SmartBpInputImagePath"),Btn("选择 BP 图片",()=>_ = PickOcrImage())),
                Row(TourTarget(Btn(ocrBusy.Value?"识别中…":"开始识别",()=>_ = StartBpOcr(),"btn btn-primary"),"SmartBpRecognizeButton"),TourTarget(Btn("停止",StopSmartBpCapture),"SmartBpRecognizeStopButton")),
                TourTarget(Tx(ocrStatus.Value),"SmartBpRecognitionStatus")),
            Card("持续监视选定的游戏窗口",Tx(selectedWindowName.Value,"subtitle"),
                SmartBpCaptureControls(),
                Row(Btn(ocrUseWgc.Value?"捕获：Windows Graphics Capture":"捕获：PrintWindow",()=>{if(!ocrBusy.Value)ocrUseWgc.Value=!ocrUseWgc.Value;})),
                Row(TourTarget(Btn(ocrAutoApply.Value?"自动填充：已启用":"启用稳定自动填充",()=>{if(ocrAutoApply.Value){ocrAutoApply.Value=false;return;}Confirm("启用自动 BP","只在明确识别的阶段、连续三帧均可信时填入待提交空槽。不会清除或覆盖已提交结果，不会切局。",()=>ocrAutoApply.Value=true);}),"SmartBpAutoApplyToggle"),Btn("撤销最后一项自动填充",UndoLastOcr)),
                Tx(ocrGateText.Value,"subtitle"),
                Tx("每 1.5 秒检测新画面。仅采集所选窗口。WGC 默认保留系统采集提示框；捕获失败或无法识别时保留当前 BP。","subtitle"))
        };
        nodes.Add(GameDataAutoFillCard(true));nodes.Add(SmartBpForceSyncCard());nodes.Add(TourTarget(SmartBpRegionEditorCard(),"SmartBpPostGamePreviewPanel"));nodes.Add(SmartBpHistoryCard());
        var evidence=smartBpEvidence;
        if(evidence is not null){
            nodes.Add(Card("阶段识别",TourTarget(Tx(evidence.Phase,"heading"),"SmartBpEvidencePhase"),Tx("未识别或低置信度结果不会覆盖当前比赛状态。","subtitle")));
            foreach(var part in evidence.Regions){
                IReadOnlyList<SmartBpRecognizedPlayerCharacterSlot> slots=part.Value.Result.PickedHun is {} h?[h]:part.Value.Result.Slots;
                nodes.Add(Card(BpRegionLabel(part.Key),slots.Select(s=>(Node)Row(
                    Tx($"{s.Index+1} · {s.CharacterName} · {s.RecognitionConfidence:P0}"),
                    Tx(s.SlotState.ToString(),"subtitle"),
                    s.SlotState==SmartBpRecognizedSlotState.Selected?Btn(s.IsAutoApplySafe?"核对后写入":"低可信 · 人工核对",()=>{if(!ReferenceEquals(evidence,smartBpEvidence)){Report("识别证据已更新，请重新核对。");return;}ConfirmBpSlot(part.Key,s);}):Tx("需人工核对","subtitle")
                )).ToArray()));
            }
            nodes.Add(Card("原始识别证据",evidence.Text.Select(e=>(Node)Box("column",Tx(BpRegionLabel(e.Key),"title"),Tx(e.Value.FullText))).ToArray()));
        }
        return new Div{Class="column",TabIndex=0,OnKeyDown=SmartBpPageKey,Children=[..nodes]};
    }
}
