using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    void BeginModalWorkflowProof()
    {
        if(!NeoApplication.CaptureTest||InitialPage!="modal-proof"||Environment.GetEnvironmentVariable("NEOBP_MODAL_FIXTURE_ROOT") is not {} output||Root?.Host?.Dispatcher is not {} dispatcher)return;
        Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
          async Task Ui(Action action){var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(()=>{try{action();t.SetResult();}catch(Exception e){t.SetException(e);}});await t.Task.WaitAsync(TimeSpan.FromSeconds(10));}
          void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+msg+Environment.NewLine);}
          Element? FindId(string id)=>FindTourElement(Root!.RootElement,e=>e.Id==id||e.GetAttribute("id")==id);
          void Click(Element? e){if(e is null)throw new InvalidOperationException("Actual target missing");var root=Root!;var r=e.GetBoundingClientRect();var point=new Point(r.X+r.Width/2,r.Y+r.Height/2);var hit=root.Input.HitTester?.HitTest(point);bool within=false;for(var h=hit;h!=null;h=h.Parent)if(ReferenceEquals(h,e)){within=true;break;}Check(within,"actual native button hit-test");root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,point,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,point,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,point,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));}
          Element? NoticeClose()=>FindTourElement(Root!.RootElement,e=>e.HasClass("af-info-close"));
          try{
            int committed=0;
            await Task.Delay(800);await Ui(()=>{Go("home");Confirm("Fixture first","First open",()=>committed++);});await Task.Delay(350);
            await Ui(()=>{Check(modalOpen.Peek()&&FindId("ConfirmCancelButton")!=null,"first initially-null content opens actual native dialog");Click(FindId("ConfirmCancelButton"));});await Task.Delay(350);
            await Ui(()=>{Check(!modalOpen.Peek()&&committed==0&&FindId("ConfirmAcceptButton")==null,"cancel closes and does not commit");Confirm("Fixture second","Reopen",()=>committed++);});await Task.Delay(350);
            await Ui(()=>{Check(FindId("ConfirmAcceptButton")!=null,"dialog can reopen after initial cancel");Click(FindId("ConfirmAcceptButton"));});await Task.Delay(350);
            await Ui(()=>{Check(committed==1&&!modalOpen.Peek(),"confirm callback exactly once");ShowModal(()=>Box("column",TourTarget(Btn("Replace",()=>Confirm("Fixture replacement","Replace while open",()=>committed+=10)),"ReplaceDialogButton")));});await Task.Delay(350);
            await Ui(()=>{Check(FindId("ReplaceDialogButton")!=null,"new content opens");Click(FindId("ReplaceDialogButton"));});await Task.Delay(350);
            await Ui(()=>{Check(modalOpen.Peek()&&FindId("ReplaceDialogButton")==null&&FindId("ConfirmAcceptButton")!=null,"modal replacement while open renders new content");Click(FindId("ConfirmAcceptButton"));});await Task.Delay(350);
            await Ui(()=>{Check(committed==11&&!modalOpen.Peek(),"replaced dialog confirms new callback only");Report("Fixture InfoBar first");});await Task.Delay(350);
            await Ui(()=>{Check(NoticeClose()!=null&&notice.Peek()=="Fixture InfoBar first","initially absent notice first opens real InfoBar");Click(NoticeClose());});await Task.Delay(350);
            await Ui(()=>{Check(NoticeClose()==null&&string.IsNullOrEmpty(notice.Peek()),"real InfoBar close updates controlled state");Report("Fixture InfoBar second");});await Task.Delay(350);
            await Ui(()=>{Check(NoticeClose()!=null&&notice.Peek()=="Fixture InfoBar second","new report reopens actual InfoBar");SaveTourProofImage(Root!,Path.Combine(output,"InfoBar.png"));Click(NoticeClose());});await Task.Delay(200);
            File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
          }catch(Exception e){File.WriteAllText(Path.Combine(output,"ERROR.txt"),e.ToString());}
          finally{await Ui(()=>HostWindow?.Close());}
        });
    }
}
