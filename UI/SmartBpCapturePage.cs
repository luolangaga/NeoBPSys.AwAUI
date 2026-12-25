using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    CancellationTokenSource? previewCaptureCancel;
    Task? previewCaptureLoop;
    readonly State<bool> previewCaptureRunning=new(false);
    readonly State<string> previewCaptureStatus=new("尚未采集");
    OcrFrame? lastOcrCaptureFrame;
    bool previewCaptureModal;
    readonly State<int> previewCaptureTick=new(0);
    void UpdateCaptureFrame(OcrFrame frame)
    {
       lastOcrCaptureFrame=frame;
       if(previewCaptureModal&&modalOpen.Value)previewCaptureTick.Value++;
    }
    void StartPreviewCapture()
    {
       if(previewCaptureRunning.Value||ocrBusy.Value||forceSyncBusy.Value||selectedGameWindow is not {} window)return;
       var cancellation=new CancellationTokenSource();previewCaptureCancel=cancellation;previewCaptureRunning.Value=true;
       bool useWgc=ocrUseWgc.Value;previewCaptureStatus.Value="已启动明确选定窗口的采集。";
       previewCaptureLoop=Run();
       async Task Run(){
         try{await Task.Run(async()=>{
           using var wgc=useWgc?new WgcSelectedWindowFrameSource(window):null;
           ISelectedFrameSource source=wgc is null?new ExplicitWindowFrameSource(window):wgc;
           while(!cancellation.IsCancellationRequested){
             try{var frame=await source.CaptureSelectedAsync(cancellation.Token);Root?.Host?.Dispatcher?.Post(()=>{if(!cancellation.IsCancellationRequested){UpdateCaptureFrame(frame);previewCaptureStatus.Value=$"选定窗口 · {frame.Width}×{frame.Height}";}});}
             catch(NoFreshWgcFrameException){}
             await Task.Delay(700,cancellation.Token);
           }
         },cancellation.Token);}
         catch(OperationCanceledException){}
         catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>previewCaptureStatus.Value="采集已停止："+ex.Message);}
         finally{await ForceOnOwnerAsync(()=>{if(ReferenceEquals(previewCaptureCancel,cancellation)){previewCaptureCancel=null;previewCaptureRunning.Value=false;}cancellation.Dispose();return Task.FromResult(true);});}
       }
    }
    void StopSmartBpCapture(){previewCaptureCancel?.Cancel();bpCancellation?.Cancel();forceSyncCancel?.Cancel();ocrAutoApply.Value=false;}
    async Task StartFullBpFlow()
    {
       if(forceSyncBusy.Value||ocrBusy.Value)return;
       previewCaptureCancel?.Cancel();if(previewCaptureLoop is {} preview)try{await preview;}catch{}
       await ForceOnOwnerAsync(async()=>{await StartContinuousBp();return true;});
    }
    void OpenOcrCapturePreview()
    {
       if(lastOcrCaptureFrame is not {} frame){Report("请先开始已选择窗口的采集。");return;}
       previewCaptureModal=true;
       ShowModal(()=>{_=previewCaptureTick.Value;var current=lastOcrCaptureFrame??frame;
          return Box("column",Tx("所选游戏窗口 · 实时灰度预览","heading"),Tx(previewCaptureStatus.Value,"subtitle"),
            new Image{Source=ImageSource.FromBytes(OcrFramePreview.Encode(current)),Style="width:560px;height:310px;object-fit:contain;"},
            Btn("关闭",()=>{previewCaptureModal=false;CloseModal();}));});
    }
    Node SmartBpCaptureControls()=>Box("column",
      Tx("只采集明确选定窗口，预览与识别分离。","subtitle"),
      Row(TourTarget(Btn("选择窗口",ChooseGameWindow),"SmartBpWindowSelector"),
          TourTarget(Btn(previewCaptureRunning.Value?"采集中…":"开始采集",StartPreviewCapture),"SmartBpStartCaptureButton"),
          TourTarget(Btn("预览",OpenOcrCapturePreview),"SmartBpPreviewButton"),
          TourTarget(Btn("停止采集/识别",StopSmartBpCapture),"SmartBpStopCaptureButton")),
      Tx(previewCaptureStatus.Value,"subtitle"),
      TourTarget(Row(TourTarget(Btn("开始完整 BP 识别",()=>_ = StartFullBpFlow(),"btn btn-primary"),"SmartBpStartFullBpFlowButton"),
          Btn("停止自动识别",()=>bpCancellation?.Cancel())),"SmartBpStartFullBpFlowBorder"),
      Tx("页面快捷键：Ctrl+Alt+P 预览 · Ctrl+Alt+B 开始完整识别 · Ctrl+Alt+S 停止 · Ctrl+Alt+R 强制同步预览","subtitle"));
    void SmartBpPageKey(KeyEvent e)
    {
      if(e.DefaultPrevented||e.IsRepeat||e.Modifiers!=(KeyModifiers.Control|KeyModifiers.Alt))return;
      switch(e.Key.ToUpperInvariant()){
        case "P":OpenOcrCapturePreview();break;case "B":_=StartFullBpFlow();break;
        case "S":StopSmartBpCapture();break;case "R":OpenForceSyncPreview();break;default:return;}
      e.PreventDefault();e.StopPropagation();
    }
}
