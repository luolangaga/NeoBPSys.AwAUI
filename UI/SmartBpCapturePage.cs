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
    Func<Node>? previewCaptureContent;
    readonly State<ImageSource?> capturePreviewImage=new((ImageSource?)null);
    bool IsCapturePreviewVisible()=>modalOpen.Peek()&&ReferenceEquals(modalContent,previewCaptureContent)&&page.Peek()=="smartbp";
    void UpdateCaptureFrame(OcrFrame frame)
    {
       lastOcrCaptureFrame=frame;
       if(IsCapturePreviewVisible())capturePreviewImage.Value=ImageSource.FromBytes(OcrFramePreview.Encode(frame));
       else if(capturePreviewImage.Peek()!=null)capturePreviewImage.Value=null;
    }
    void StartPreviewCapture()
    {
        if(OriginalTourActive){Report("教程不会采集真实游戏窗口；可查看原控件说明");return;}
       if(previewCaptureRunning.Value||ocrBusy.Value||forceSyncBusy.Value)return;
       if(selectedGameWindow is not {} window){Report("请先明确选择游戏窗口。");return;}
       var cancellation=new CancellationTokenSource();previewCaptureCancel=cancellation;previewCaptureRunning.Value=true;
       bool useWgc=ocrUseWgc.Value;previewCaptureStatus.Value="已启动明确选定窗口的采集。";
       previewCaptureLoop=Run();
       async Task Run(){
         try{await Task.Run(async()=>{
           using var wgc=useWgc?new WgcSelectedWindowFrameSource(window):null;
           ISelectedFrameSource source=wgc is null?new ExplicitWindowFrameSource(window):wgc;
           while(!cancellation.IsCancellationRequested){
             try{var frame=await source.CaptureSelectedAsync(cancellation.Token);Root?.Host?.Dispatcher?.Post(()=>{if(!cancellation.IsCancellationRequested&&ReferenceEquals(previewCaptureCancel,cancellation)){if(page.Peek()!="smartbp"){cancellation.Cancel();return;}UpdateCaptureFrame(frame);previewCaptureStatus.Value=$"选定窗口 · {frame.Width}×{frame.Height}";}});}
             catch(NoFreshWgcFrameException){await ForceOnOwnerAsync(()=>{if(page.Peek()!="smartbp")cancellation.Cancel();return Task.FromResult(true);}).WaitAsync(cancellation.Token);}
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
        if(OriginalTourActive){Report("教程不会采集真实游戏窗口；可查看原控件说明");return;}
       if(forceSyncBusy.Value||ocrBusy.Value)return;
       previewCaptureCancel?.Cancel();if(previewCaptureLoop is {} preview)try{await preview;}catch{}
       await ForceOnOwnerAsync(async()=>{await StartContinuousBp();return true;});
    }
    void OpenOcrCapturePreview()
    {
        if(OriginalTourActive){Report("教程不会采集真实游戏窗口；可查看原控件说明");return;}
       if(lastOcrCaptureFrame is not {} frame){Report("请先开始已选择窗口的采集。");return;}
       capturePreviewImage.Value=ImageSource.FromBytes(OcrFramePreview.Encode(frame));
       previewCaptureContent=()=>{var current=capturePreviewImage.Value;
          return Box("column",Tx("所选游戏窗口 · 实时灰度预览","heading"),Tx(previewCaptureStatus.Value,"subtitle"),
            current is null?Tx("预览已暂停。","subtitle"):new Image{Source=current,Style="width:560px;height:310px;object-fit:contain;"},
            TourTarget(Btn("关闭",()=>{previewCaptureContent=null;capturePreviewImage.Value=null;CloseModal();}),"SmartBpCloseCapturePreview"));};ShowModal(previewCaptureContent);
    }
    Node SmartBpCaptureControls()=>Box("column",
      Tx("只采集明确选定窗口，预览与识别分离。","subtitle"),
      Row(TourTarget(Btn("选择窗口",ChooseGameWindow),"SmartBpWindowSelector"),
          TourTarget(Btn(previewCaptureRunning.Value?"采集中…":"开始采集",StartPreviewCapture),"SmartBpStartCaptureButton"),
          TourTarget(Btn("预览",OpenOcrCapturePreview),"SmartBpPreviewButton"),
          TourTarget(Btn("停止采集/识别",StopSmartBpCapture),"SmartBpStopCaptureButton")),
      TourTarget(Tx(previewCaptureStatus.Value,"subtitle"),"SmartBpCaptureStatus"),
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
