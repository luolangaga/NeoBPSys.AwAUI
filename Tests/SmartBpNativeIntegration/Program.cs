using NeoBPSys.AwAUI.Ocr;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.Core.Enums;
using CoreCamp=neo_bpsys_wpf.Core.Enums.Camp;
using System.Diagnostics;
int pass=0,fail=0;
void Check(bool condition,string label){if(condition){Console.WriteLine("PASS "+label);pass++;}else{Console.WriteLine("FAIL "+label);fail++;}}
string fixtures=args[0],resources=args[1];
string tess=Path.Combine(AppContext.BaseDirectory,"OcrRuntime","tessdata"),lib=Path.Combine(AppContext.BaseDirectory,"OcrRuntime","win-x64","tesseract50.dll");
using var shared=new PortableSharedDataService(new Settings{Language=LanguageKey.zh_Hans},resources);
shared.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;
var game=shared.CurrentGame;
var selection=new PortableCharacterSelectionService(shared);
Check(game.CurrentSurBannedList.Count>game.BpSlotCommitState.SurvivorBans.Length,"legacy excess ban collection reproduced");Check(game.CurrentSurBannedList[0]!=null&&PortableSmartBpSlotPolicy.CanApplyPending(game.CurrentSurBannedList[0],game.BpSlotCommitState.SurvivorBans[0]),"legacy nonnull empty placeholder accepted only pending");Check(!PortableSmartBpSlotPolicy.CanApplyPending(game.CurrentSurBannedList[0],BpSlotCommitState.CommittedEmpty),"explicit committed empty never automatic write");
int writes=0;selection.CharacterBanned+=(_,_)=>writes++;
var centered=new ExplicitFileFrameSource(Path.Combine(fixtures,"synthetic-ban-centered.png"));
var bold=new ExplicitFileFrameSource(Path.Combine(fixtures,"synthetic-ban.png"));
var watch=Stopwatch.StartNew();
SmartBpEvidence evidence;
using(var engine=new NativeTesseractOcr(tess,"chi_sim+eng",lib)){
  var service=new SmartBpNativeService(engine);
  evidence=await service.RecognizeBpAsync(centered);
  Console.WriteLine("FIRST IMAGE ms="+watch.ElapsedMilliseconds+", phase="+evidence.Phase);
  Check(BpStableEvidenceTracker.Classify(evidence).EligibleRegion==SmartBpRecognitionRegion.RightTop,"actual screenshot stage gates exclusively survivor ban");
  var tracker=new BpStableEvidenceTracker();
  var selected=evidence.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots;
  Check(selected.Count==4&&selected.All(s=>s.IsAutoApplySafe&&s.RecognitionConfidence>=.9),"all four centered actual OCR roles meet unchanged safety threshold");
  Check(tracker.Observe(evidence).Count==0,"first independent fixture frame not applied");
  watch.Restart();var second=await service.RecognizeBpAsync(centered);Check(tracker.Observe(second).Count==0,"second independent fixture frame not applied");
  var third=await service.RecognizeBpAsync(centered);var ops=tracker.Observe(third);
  Check(ops.Count==4&&service.RegionCacheHits>=14,"third independent fixture frame emits four operations; unchanged-region cache active");
  Console.WriteLine("SECOND/THIRD ms="+watch.ElapsedMilliseconds);
  foreach(var op in ops){var resolved=selection.ResolveCharacterDetailed(op.Character,CoreCamp.Sur);if(!resolved.IsAutoApplySafe||resolved.Score<.90||resolved.Character is not {} character)throw new InvalidOperationException("canonical role unresolved");if(PortableSmartBpSlotPolicy.CanApplyPending(game.CurrentSurBannedList[op.Index],game.BpSlotCommitState.SurvivorBans[op.Index]))await selection.BanCharacterAsync(CoreCamp.Sur,op.Index,character,false);}
  Check(writes==4&&game.BpSlotCommitState.SurvivorBans.All(s=>s==BpSlotCommitState.CommittedCharacter),"actual Core committed four bans exactly once");
  Check(game.CurrentSurBannedList.Take(game.BpSlotCommitState.SurvivorBans.Length).Select(c=>c?.ImageFileName).SequenceEqual(selected.Select(s=>selection.ResolveCharacterDetailed(s.CharacterName,CoreCamp.Sur).Character?.ImageFileName)),"actual Core canonical visual slots match screenshot evidence");
  var repeat=await service.RecognizeBpAsync(centered);Check(tracker.Observe(repeat).Count==0&&writes==4,"fourth independent fixture frame causes no duplicate write");
  using var cancel=new CancellationTokenSource();cancel.Cancel();
  try{await service.RecognizeBpAsync(centered,token:cancel.Token);Check(false,"paused capture rejects cancelled input");}catch(OperationCanceledException){Check(true,"paused capture rejects cancelled input");}
  watch.Restart();var changed=await service.RecognizeBpAsync(bold);Console.WriteLine("CHANGED IMAGE ms="+watch.ElapsedMilliseconds+", phase="+changed.Phase);
  Check(changed.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots.All(s=>s.SlotState==SmartBpRecognizedSlotState.Selected),"noncentered bold four labels actual OCR");
}
using(var restarted=new NativeTesseractOcr(tess,"chi_sim+eng",lib)){
  var service=new SmartBpNativeService(restarted);
  watch.Restart();var fresh=await service.RecognizeBpAsync(centered);Console.WriteLine("REOPEN OCR ms="+watch.ElapsedMilliseconds);
  var tracker=new BpStableEvidenceTracker();
  Check(tracker.Observe(fresh).Count==0&&tracker.Observe(fresh).Count==0,"new OCR session begins with empty stability history");
  foreach(var op in tracker.Observe(fresh)){if(!PortableSmartBpSlotPolicy.CanApplyPending(game.CurrentSurBannedList[op.Index],game.BpSlotCommitState.SurvivorBans[op.Index]))continue;throw new InvalidOperationException("unexpected pending slot after restart");}
  Check(writes==4,"restarted session cannot duplicate committed Core operation (pending guard)");
  // A deliberate prior manual correction is represented by a real Core write, not synthetic OCR evidence.
  var original=game.CurrentSurBannedList[0]!;
  var other=shared.SurCharaDict.Values.First(c=>c.ImageFileName!=null&&!game.CurrentSurBannedList.Any(x=>x?.ImageFileName==c.ImageFileName));
  await selection.BanCharacterAsync(CoreCamp.Sur,0,other,false);
  BpSyncHost Snapshot()=>new(game.Guid,(int)game.GameProgress,"fixture-team",0,false,[],
     game.CurrentSurBannedList.Take(PortableSmartBpSlotPolicy.AuthoritativeCount(game.CurrentSurBannedList.Count,game.BpSlotCommitState.SurvivorBans.Length)).Select((c,i)=>new BpSyncSlot(SmartBpRecognitionRegion.RightTop,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(c),game.BpSlotCommitState.SurvivorBans[i]==BpSlotCommitState.Pending?BpSyncSlotState.Pending:game.BpSlotCommitState.SurvivorBans[i]==BpSlotCommitState.CommittedEmpty?BpSyncSlotState.CommittedEmpty:BpSyncSlotState.CommittedCharacter)).ToArray());
  string? Canonical(SmartBpRecognitionRegion r,string raw){var x=selection.ResolveCharacterDetailed(raw,CoreCamp.Sur);return x.IsAutoApplySafe&&x.Score>=.9?x.Character?.ImageFileName:null;}
  var old=Snapshot();var plan=BpForceSyncPlanner.Build(old,fresh,3,Canonical);
  Check(plan.Operations.Count==1&&plan.Operations[0].Index==0&&plan.Operations[0].Before==other.ImageFileName&&plan.Operations[0].After==original.ImageFileName,"actual screenshot reconciliation previews only existing incorrect slot");
  Check(writes==5&&game.CurrentSurBannedList[0]==other,"preview did not write Core");
  foreach(var op in plan.Operations){var projected=BpForceSyncPlanner.ProjectOperation(Snapshot(),op);var candidate=shared.SurCharaDict.Values.Single(c=>c.ImageFileName==op.After);await selection.BanCharacterAsync(CoreCamp.Sur,op.Index,candidate,false);Check(BpForceSyncPlanner.SameHost(projected,Snapshot()),"confirmed actual Core correction matches projection");}
  Check(writes==6&&ReferenceEquals(game.CurrentSurBannedList[0],original),"actual Core committed only confirmed correction");
  Check(BpForceSyncPlanner.Build(Snapshot(),fresh,4,Canonical).Operations.Count==0&&writes==6,"reconciliation repeated screenshot is idempotent");
  Check(!BpForceSyncPlanner.SameHost(old,Snapshot()),"stale reconciliation preview cannot replay");
  using(var defaults=new PortableSharedDataService(new Settings{Language=LanguageKey.zh_Hans},resources)){
     defaults.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;var g=defaults.CurrentGame;var selectDefault=new PortableCharacterSelectionService(defaults);int exactWrites=0;selectDefault.CharacterBanned+=(_,_)=>exactWrites++;
     var states=g.BpSlotCommitState;
     BpSyncSlotState State(BpSlotCommitState s)=>s switch{BpSlotCommitState.CommittedCharacter=>BpSyncSlotState.CommittedCharacter,BpSlotCommitState.CommittedEmpty=>BpSyncSlotState.CommittedEmpty,_=>BpSyncSlotState.Pending};
     BpSyncHost FullDefault(){
       var all=new List<BpSyncSlot>();
       for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(g.CurrentSurBannedList.Count,states.SurvivorBans.Length);i++)all.Add(new(SmartBpRecognitionRegion.RightTop,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.CurrentSurBannedList[i]),State(states.SurvivorBans[i])));
       for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(g.CurrentHunBannedList.Count,states.HunterBans.Length);i++)all.Add(new(SmartBpRecognitionRegion.LeftTop,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.CurrentHunBannedList[i]),State(states.HunterBans[i])));
       for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(g.SurPlayerList.Count,states.SurvivorPicks.Length);i++)all.Add(new(SmartBpRecognitionRegion.LeftBottom,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.SurPlayerList[i].Character),State(states.SurvivorPicks[i]),g.SurPlayerList[i].Member.Name));
       all.Add(new(SmartBpRecognitionRegion.RightBottom,0,PortableSmartBpSlotPolicy.CanonicalSlotImage(g.HunPlayer.Character),State(states.HunterPick),g.HunPlayer.Member.Name));
       return new(g.Guid,(int)g.GameProgress,"fixture-default",0,false,[],all);
     }
     var defaultsSnapshot=FullDefault();
     Check(defaultsSnapshot.Slots.Count==11&&defaultsSnapshot.Slots.All(x=>x.Character==null&&x.State==BpSyncSlotState.Pending),"default ForceSync captures exact 4/2/4/1 canonical-null authoritative slots without out-of-range");
     Check(PortableSmartBpSlotPolicy.CanApplyPending(g.SurPlayerList[0].Character,states.SurvivorPicks[0])&&PortableSmartBpSlotPolicy.CanApplyPending(g.HunPlayer.Character,states.HunterPick),"normal survivor and hunter empty pending roles accepted");
     var real=selectDefault.ResolveCharacterDetailed(fresh.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots[0].CharacterName,CoreCamp.Sur).Character!;
     Check(!PortableSmartBpSlotPolicy.CanApplyPending(real,BpSlotCommitState.Pending)&&!PortableSmartBpSlotPolicy.CanApplyPending(null,BpSlotCommitState.CommittedCharacter)&&!PortableSmartBpSlotPolicy.CanApplyPending(null,BpSlotCommitState.CommittedEmpty),"inconsistent nonempty pending and locked/explicitly empty protected");
     string? CanonicalDefault(SmartBpRecognitionRegion region,string raw){var c=selectDefault.ResolveCharacterDetailed(raw,region is SmartBpRecognitionRegion.LeftTop or SmartBpRecognitionRegion.RightBottom?CoreCamp.Hun:CoreCamp.Sur);return c.IsAutoApplySafe&&c.Score>=.9?c.Character?.ImageFileName:null;}
     var defaultPlan=BpForceSyncPlanner.Build(defaultsSnapshot,fresh,3,CanonicalDefault);
     Check(defaultPlan.Operations.Count==4&&defaultPlan.Operations.All(op=>op.Before==null&&op.BeforeState==BpSyncSlotState.Pending)&&exactWrites==0,"actual screenshot ForceSync previews four initially nonnull legacy placeholders without mutation");
     foreach(var op in defaultPlan.Operations){var projected=BpForceSyncPlanner.ProjectOperation(FullDefault(),op);await selectDefault.BanCharacterAsync(CoreCamp.Sur,op.Index,defaults.SurCharaDict.Values.Single(c=>c.ImageFileName==op.After),true);Check(BpForceSyncPlanner.SameHost(projected,FullDefault()),"default verified projection after write "+op.Index);}
     Check(exactWrites==4&&BpForceSyncPlanner.Build(FullDefault(),fresh,4,CanonicalDefault).Operations.Count==0,"confirmed default force-sync writes four once and repeat is no-op");
  }

}
Console.WriteLine($"TOTAL {pass} PASS {fail} FAIL");return fail>0?1:0;
