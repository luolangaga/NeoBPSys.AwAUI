using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
using CoreCommit=neo_bpsys_wpf.Core.Models.BpSlotCommitState;
using CoreProgress=neo_bpsys_wpf.Core.Enums.GameProgress;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    bool smartBpPhaseProofStarted;
    void BeginSmartBpPhaseProof()
    {
        if(smartBpPhaseProofStarted||!NeoApplication.CaptureTest||Environment.GetEnvironmentVariable("NEOBP_SMARTBP_PHASE_PROOF_ROOT") is not {} output||
           Environment.GetEnvironmentVariable("NEOBP_SMARTBP_PHASE_PROOF_FRAMES") is not {} frames||Root?.Host?.Dispatcher is not {} dispatcher)return;
        smartBpPhaseProofStarted=true;Directory.CreateDirectory(output);
        _=Task.Run(async()=>{
           async Task Ui(Func<Task> action){var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);dispatcher.Post(async()=>{try{await action();t.SetResult();}catch(Exception e){t.SetException(e);}});await t.Task.WaitAsync(TimeSpan.FromSeconds(12));}
           Task Do(Action a)=>Ui(()=>{a();return Task.CompletedTask;});
           void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);File.AppendAllText(Path.Combine(output,"proof.txt"),"PASS "+label+Environment.NewLine);}
           Element? Find(string id)=>FindTourElement(Root!.RootElement,e=>e.Id==id||e.GetAttribute("id")==id);
           void ClickNow(Element? el,string name){if(el==null)throw new InvalidOperationException("Missing "+name);var root=Root!;var r=el.GetBoundingClientRect();var center=new Point(r.X+r.Width/2,r.Y+r.Height/2);var hit=root.Input.HitTester?.HitTest(center);bool within=false;for(var p=hit;p!=null;p=p.Parent)if(ReferenceEquals(p,el)){within=true;break;}Check(within,"pointer hit "+name);
             root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move,PointerType.Mouse,1,center,PointerButtons.None,PointerButtons.None,KeyModifiers.None,TimeSpan.Zero));
             root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Down,PointerType.Mouse,1,center,PointerButtons.Left,PointerButtons.Left,KeyModifiers.None,TimeSpan.FromMilliseconds(1)));
             root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Up,PointerType.Mouse,1,center,PointerButtons.Left,PointerButtons.None,KeyModifiers.None,TimeSpan.FromMilliseconds(2)));}
           async Task Click(string id){await Do(()=>{var el=Find(id)??throw new InvalidOperationException("No element "+id);var b=el.GetBoundingClientRect();var c=el.GetClippingRect();if(el.GetScrollContainer() is {} scroll&&(b.Y<c.Y||b.Y+b.Height>c.Y+c.Height))_=scroll.ScrollTo(scroll.OffsetX,scroll.OffsetY+b.Y-c.Y-28);});await Task.Delay(400);await Do(()=>ClickNow(Find(id),id));await Task.Delay(350);}
           try{
              using var engine=new NativeTesseractOcr(Path.Combine(AppContext.BaseDirectory,"OcrRuntime","tessdata"),"chi_sim+eng",Path.Combine(AppContext.BaseDirectory,"OcrRuntime","win-x64","tesseract50.dll"));
              var service=new SmartBpNativeService(engine);var session=ocrAutoApply.Session;using var stop=new CancellationTokenSource();int sequence=0;
              async Task Observe(string name,int repeat=1,long? forcedEpoch=null){for(int i=0;i<repeat;i++){long epoch=forcedEpoch??session.Epoch;var evidence=await service.RecognizeBpAsync(new ExplicitFileFrameSource(Path.Combine(frames,name+".png")));await Ui(async()=>{smartBpEvidence=evidence;ocrSourceGame=game;ocrSourceProgress=game.GameProgress;ocrSourceSurTeam=game.SurTeam;ocrSourceHunTeam=game.HunTeam;if(!stop.IsCancellationRequested&&session.TryAcceptFrame(epoch,++sequence)){using var work=CancellationTokenSource.CreateLinkedTokenSource(stop.Token,session.EpochToken);await ProcessStableObservationAsync(session,evidence,sequence,work.Token);}});}}
              int Chosen()=>game.BpSlotCommitState.SurvivorPicks.Count(s=>s==CoreCommit.CommittedCharacter);
              await Do(()=>{Go("smartbp");game.GameProgress=CoreProgress.Game1FirstHalf;for(int i=0;i<4;i++)game.SurPlayerList[i].Member.Name=new[]{"Alpha","Bravo","Charlie","Delta"}[i];game.HunPlayer.Member.Name="Hunter";Refresh();});
              await Task.Delay(900);
              await Observe("pick-sur",3);await Do(()=>Check(!ocrAutoApply.Peek()&&Chosen()==0,"disabled actual auto leaves all pending despite three OCR frames"));
              await Click("SmartBpAutoApplyToggle");await Do(()=>Check(modalOpen.Peek()&&Find("ConfirmAcceptButton")!=null,"actual auto enable requires confirmation"));
              await Click("ConfirmAcceptButton");await Do(()=>Check(ocrAutoApply.Peek(),"confirmed actual auto state on"));
              await Observe("pick-sur-partial",2);await Do(()=>Check(Chosen()==0,"fresh enable needs three new frames"));
              long previousEpoch=session.Epoch;var previousEpochToken=session.EpochToken;
              await Click("SmartBpAutoApplyToggle");await Click("SmartBpAutoApplyToggle");await Click("ConfirmAcceptButton");
              await Do(()=>Check(previousEpochToken.IsCancellationRequested&&session.Epoch>previousEpoch,"actual toggle false/true without frames invalidates old epoch immediately"));
              await Observe("pick-sur-partial",1,previousEpoch);await Do(()=>Check(Chosen()==0,"old capture completing after actual re-enable cannot write"));
              await Observe("pick-sur-partial",2);await Do(()=>Check(Chosen()==0,"after rapid toggle two fresh actual frames still pending"));
              await Observe("pick-sur-partial");await Do(()=>Check(Chosen()==1&&game.BpSlotCommitState.SurvivorPicks[2]==CoreCommit.CommittedCharacter,"actual app writes third partial slot only"));
              await Observe("pick-sur",3);await Do(()=>Check(Chosen()==4,"actual app fills four correct survivor roles"));
              var before=game.SurPlayerList.Select(x=>x.Character?.ImageFileName).ToArray();
              await Click("SmartBpAutoApplyToggle");await Do(()=>Check(!ocrAutoApply.Peek(),"actual disable toggle updates state"));
              await Observe("distribution",3);await Do(()=>Check(game.SurPlayerList.Select(x=>x.Character?.ImageFileName).SequenceEqual(before),"disabled distribution cannot swap"));
              await Click("SmartBpAutoApplyToggle");await Click("ConfirmAcceptButton");
              await Observe("distribution",2);await Do(()=>Check(game.SurPlayerList.Select(x=>x.Character?.ImageFileName).SequenceEqual(before),"re-enable cannot consume old disabled distribution frames"));
              await Observe("distribution");await Do(()=>Check(game.SurPlayerList[0].Character?.ImageFileName==before[1]&&game.SurPlayerList[1].Character?.ImageFileName==before[0]&&game.SurPlayerList[2].Character?.ImageFileName==before[2],"actual app applies stable complete identity swap"));
              await Observe("distribution",2);await Do(()=>Check(game.SurPlayerList[0].Character?.ImageFileName==before[1],"repeated distribution does not re-swap"));
              await Observe("map");await Click("SmartBpForcePreviewButton");await Do(()=>Check(!modalOpen.Peek()&&!string.IsNullOrEmpty(notice.Peek()),"actual force button on unknown map shows notice not confirmation"));
              await Do(()=>{var close=FindTourElement(Root!.RootElement,e=>e.HasClass("af-info-close"));ClickNow(close,"InfoBar Close");});
              await Observe("ban-hun-confirmable");await Do(()=>Check(game.BpSlotCommitState.HunterBans[1]==CoreCommit.Pending,"single fresh hunter-ban screenshot does not auto-commit"));
              await Click("SmartBpForcePreviewButton");await Do(()=>Check(modalOpen.Peek(),"actual force preview opens for trusted current evidence"));
              await Click("SmartBpForceApplyButton");
              await Task.Delay(1200);await Do(()=>Check(!ocrAutoApply.Peek()&&game.BpSlotCommitState.HunterBans[1]==CoreCommit.CommittedCharacter&&forceUndo!=null,"manual force succeeds despite invalidated automatic epoch"));
              await Do(()=>bpCancellation=stop);
              await Click("SmartBpStopCaptureButton");await Do(()=>Check(stop.IsCancellationRequested&&!ocrAutoApply.Peek(),"actual stop cancels selected session and disables auto"));
              await Observe("pick-hun",3);await Do(()=>Check(game.BpSlotCommitState.HunterPick==CoreCommit.Pending,"cancelled session cannot write hunter"));
              await Do(()=>{bpCancellation=null;SaveTourProofImage(Root!,Path.Combine(output,"SmartBpPhaseProof.png"));});File.WriteAllText(Path.Combine(output,"FINISHED"),"success");
           }catch(Exception ex){File.WriteAllText(Path.Combine(output,"ERROR.txt"),ex.ToString());}
           finally{await Do(()=>HostWindow?.Close());}
        });
    }
}
