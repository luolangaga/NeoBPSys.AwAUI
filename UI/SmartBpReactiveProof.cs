using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    bool smartBpReactiveProofStarted;
    void BeginSmartBpReactiveProof()
    {
        if(smartBpReactiveProofStarted||!NeoApplication.CaptureTest||Environment.GetEnvironmentVariable("NEOBP_SMARTBP_REACTIVE_FIXTURE_ROOT") is not {} output||Environment.GetEnvironmentVariable("NEOBP_SMARTBP_REACTIVE_FIXTURE_PNG") is not {} sample||Root?.Host?.Dispatcher is not {} dispatcher)return;
        smartBpReactiveProofStarted=true;Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
            async Task Ui(Action action){var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{action();t.SetResult();}catch(Exception e){t.SetException(e);}});await t.Task.WaitAsync(TimeSpan.FromSeconds(12));}
            void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+label+Environment.NewLine);}
            Element? Find(string id)=>FindTourElement(Root!.RootElement,e=>e.Id==id);
            Element? NoticeClose()=>FindTourElement(Root!.RootElement,e=>e.HasClass("af-info-close"));
            void ClickNow(Element? target,string label){if(target is null)throw new InvalidOperationException("Missing "+label);var root=Root!;var r=target.GetBoundingClientRect();var c=new Point(r.X+r.Width/2,r.Y+r.Height/2);var hit=root.Input.HitTester?.HitTest(c);bool within=false;for(var p=hit;p!=null;p=p.Parent)if(ReferenceEquals(p,target)){within=true;break;}Check(within,"native pointer hit "+label);root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,c,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,c,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));}
            async Task Click(string id){
                await Ui(()=>{var target=Find(id)??throw new InvalidOperationException("No element "+id);var r=target.GetBoundingClientRect();var clip=target.GetClippingRect();if(target.GetScrollContainer() is {} scroll && (r.Y<clip.Y||r.Y+r.Height>clip.Y+clip.Height))_=scroll.ScrollTo(scroll.OffsetX,scroll.OffsetY+r.Y-clip.Y-28);});
                await Task.Delay(450);await Ui(()=>ClickNow(Find(id),id));await Task.Delay(400);
            }
            async Task CloseNotice(){await Ui(()=>{Check(NoticeClose()!=null&&!string.IsNullOrEmpty(notice.Peek()),"real SmartBP error InfoBar visible");ClickNow(NoticeClose(),"InfoBar Close");});await Task.Delay(350);}
            try{
                var frame=await OcrFrame.LoadExplicitFileAsync(sample);await Ui(()=>Go("smartbp"));await Task.Delay(800);
                await Click("SmartBpPreviewButton");await CloseNotice();
                await Click("SmartBpStartCaptureButton");await CloseNotice();
                await Ui(()=>UpdateCaptureFrame(frame));
                await Click("SmartBpPreviewButton");await Ui(()=>Check(modalOpen.Peek()&&capturePreviewImage.Peek()!=null&&Find("SmartBpCloseCapturePreview")!=null,"first real preview modal uses synthetic frame"));
                await Ui(()=>{var old=capturePreviewImage.Peek();UpdateCaptureFrame(frame);Check(!ReferenceEquals(old,capturePreviewImage.Peek()),"visible preview receives new rendered image");});
                await Click("SmartBpCloseCapturePreview");await Ui(()=>{UpdateCaptureFrame(frame);Check(!modalOpen.Peek()&&capturePreviewImage.Peek()==null,"hidden preview releases image and does not reencode");});
                await Click("SmartBpRapidManifestButton");await Ui(()=>Check(modalOpen.Peek()&&Find("SmartBpRapidManifestClose")!=null,"first model manifest opens actual dialog"));await Click("SmartBpRapidManifestClose");
                await Click("SmartBpForcePreviewButton");await CloseNotice();
                using(var cancel=new CancellationTokenSource()){await Ui(()=>{bpCancellation=cancel;ocrBusy.Value=true;});await Click("SmartBpStopCaptureButton");await Ui(()=>{Check(cancel.IsCancellationRequested,"actual stop routes pending OCR cancellation");bpCancellation=null;ocrBusy.Value=false;});}
                await Click("SmartBpExpandRegions");await Ui(()=>Check(showOcrRegions.Peek()&&Find("SmartBpRegionPreviewPanel")!=null&&Find("SmartBpInputRegionX")!=null,"initially collapsed region editor mounts actual controls"));
                await Click("SmartBpRegionSelect-RightTop");await Ui(()=>Check(editedOcrRegion.Peek()==SmartBpRecognitionRegion.RightTop&&regionX.Value.Length>0,"real region selection updates draft"));
                await Ui(()=>{regionX.Value="invalid";regionLayoutRevision.Value++;});await Click("SmartBpApplyRegionNumbers");await Ui(()=>Check(regionEditorStatus.Peek().Contains("invalid",StringComparison.OrdinalIgnoreCase)||regionEditorStatus.Peek().Length>5,"invalid region values report error"));
                await Click("SmartBpCollapseRegions");await Ui(()=>Check(!showOcrRegions.Peek()&&Find("SmartBpRegionPreviewPanel")==null,"region collapse removes heavy preview"));
                await Ui(()=>{ocrImagePath.Value=sample;Refresh();});await Click("SmartBpRecognizeButton");
                for(int i=0;i<80;i++){bool done=false;await Ui(()=>done=!ocrBusy.Peek());if(done)break;await Task.Delay(250);}
                await Ui(()=>Check(!ocrBusy.Peek()&&smartBpEvidenceState.Peek()!=null&&Find("SmartBpEvidencePhase")!=null,"real local OCR transitions initially-null evidence into mounted page"));
                await Ui(()=>SaveTourProofImage(Root!,Path.Combine(output,"SmartBpReactive.png")));
                File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
            }catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}
            finally{await Ui(()=>HostWindow?.Close());}
        });
    }
}
