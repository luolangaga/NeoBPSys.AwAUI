using NeoBPSys.AwAUI.Ocr;
if(args.Length!=2)throw new ArgumentException("Pass generated synthetic phase frames and existing deployed OcrRuntime directory");
string frames=args[0],runtime=args[1];int pass=0,fail=0;
void Check(bool value,string description){Console.WriteLine((value?"PASS ":"FAIL ")+description);if(value)pass++;else fail++;}
using var engine=new NativeTesseractOcr(Path.Combine(runtime,"tessdata"),"chi_sim+eng",Path.Combine(runtime,"win-x64","tesseract50.dll"));
var svc=new SmartBpNativeService(engine);
async Task<(OcrFrame Frame,SmartBpEvidence Evidence)> Read(string name){var f=await new ExplicitFileFrameSource(Path.Combine(frames,name+".png")).CaptureSelectedAsync();return(f,await svc.RecognizeBpAsync(f));}
var pick=await Read("pick-sur-partial");var hunter=await Read("pick-hun");var dist=await Read("distribution"); 
var session=new BpAutomaticObservationSession();long sequence=0;
BpAutomaticObservation Observe((OcrFrame Frame,SmartBpEvidence Evidence) data,long epoch){if(!session.TryAcceptFrame(epoch,++sequence))return new([],null);return session.Observe(data.Evidence,true);}
Check(!session.TryAcceptFrame(session.Epoch,++sequence),"disabled frame cannot start automatic history");
session.SetEnabled(true);long old=session.Epoch;var token=session.EpochToken;
Check(Observe(pick,old).Operations.Count==0&&Observe(pick,old).Operations.Count==0,"two actual old pick observations remain pending");
session.SetEnabled(false);session.SetEnabled(true);long fresh=session.Epoch;
Check(fresh>old&&token.IsCancellationRequested&&session.FirstAutomaticSequence==null,"rapid false/true without disabled frame invalidates old work immediately");
Check(Observe(pick,old).Operations.Count==0&&!session.IsCurrent(old)&&session.FirstAutomaticSequence==null,"in-flight capture from old epoch never advances current tracker/history");
Check(Observe(pick,fresh).Operations.Count==0&&Observe(pick,fresh).Operations.Count==0,"new epoch first two real frames still pending");
var accepted=Observe(pick,fresh);Check(accepted.Operations.Count==1&&accepted.Operations[0].Index==2,"third real fresh pick commits only physical survivor slot 2");
Check(Observe(pick,fresh).Operations.Count==0,"subsequent same frame idempotent");
var retained=session.Epoch;session.SetEnabled(true);Check(session.Epoch==retained,"assign same enabled value does not clear valid evidence");
Check(Observe(dist,fresh).Distribution==null&&Observe(dist,fresh).Distribution==null,"two distribution observations insufficient");
session.SetEnabled(false);session.SetEnabled(true);fresh=session.Epoch;
Check(Observe(dist,fresh).Distribution==null&&Observe(dist,fresh).Distribution==null,"rapid toggle also clears identity-permutation observations");
Check(Observe(dist,fresh).Distribution!=null&&Observe(dist,fresh).Distribution==null,"fresh third distribution once, duplicate suppressed");
var history=new BpHistoricalFrameReview();long seq=0;var now=DateTimeOffset.UtcNow;
long Add((OcrFrame Frame,SmartBpEvidence Evidence) data)=>history.Add(data.Frame,data.Evidence,now.AddMilliseconds(++seq*100));
var workflow=new BpWorkflowStep[]{new(0,SmartBpRecognitionRegion.LeftBottom,[2]),new(1,SmartBpRecognitionRegion.RightBottom,[0])};
for(int i=0;i<3;i++)Add(pick);
long current=Add(hunter);var unfiltered=history.Review(workflow,0,current,(_,_)=>true);
Check(unfiltered.Candidates.Count==1&&unfiltered.Candidates[0].FirstFrame==1,"old committed-safe historical candidate available to explicit/manual review");
Check(history.Review(workflow,0,current,(_,_)=>true,8,current).Candidates.Count==0,"automatic history restricts source sequences after mode edge");
// Repeat the same character without altering its pixels. Crossing an epoch cannot reuse old samples;
// three fresh observations before the next phase are required. The full manual review remains intact.
long first=Add(pick);Add(pick);current=Add(hunter);
Check(history.Review(workflow,0,current,(_,_)=>true,8,first).Candidates.Count==0,"only two new same-character history frames cannot catch up");
first=Add(pick);Add(pick);Add(pick);current=Add(hunter);
var freshReview=history.Review(workflow,0,current,(_,_)=>true,8,first);
Check(freshReview.Candidates.Count==1&&freshReview.Candidates[0].FirstFrame==first,"three new same-character frames can catch up despite previous history");
Check(history.Snapshot().Count==11&&history.Find(1)!=null,"filter does not erase historical source frames");
// Force is an explicitly confirmed plan, independent of automatic mode or its cancelled token.
var slots=Enumerable.Range(0,4).Select(i=>new BpSyncSlot(SmartBpRecognitionRegion.LeftBottom,i,null,BpSyncSlotState.Pending)).ToArray();
var host=new BpSyncHost(Guid.NewGuid(),0,"fixture",0,false,[],slots);
session.SetEnabled(false);var cancelled=session.EpochToken;session.SetEnabled(true);
using var manualForce=new CancellationTokenSource();
var plan=BpForceSyncPlanner.Build(host,pick.Evidence,1,(_,name)=>name);
Check(cancelled.IsCancellationRequested&&!manualForce.IsCancellationRequested&&plan.Operations.Count==1,"manual force plan remains valid independently of cancelled automatic epoch");
var projected=BpForceSyncPlanner.ProjectOperation(host,plan.Operations.Single());
Check(projected.Slots[2].State==BpSyncSlotState.CommittedCharacter&&projected.Slots.Where(s=>s.Index!=2).All(s=>s.State==BpSyncSlotState.Pending),"explicit manual force projection applies target only");
Check(BpForceSyncPlanner.Build(projected,pick.Evidence,1,(_,name)=>name).Operations.Count==0,"manual force remains idempotent");
Console.WriteLine($"TOTAL {pass} PASS {fail} FAIL");return fail==0?0:1;
