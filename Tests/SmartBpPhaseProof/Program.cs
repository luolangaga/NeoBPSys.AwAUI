using NeoBPSys.AwAUI.Ocr;
using NeoBPSys.AwAUI;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Core.Services;
using neo_bpsys_wpf.Core.Enums;
using CoreCamp=neo_bpsys_wpf.Core.Enums.Camp;
using System.Diagnostics;
int pass=0,fail=0;
void Check(bool condition,string label){if(condition){Console.WriteLine("PASS "+label);pass++;}else{Console.WriteLine("FAIL "+label);fail++;}}
string frames=args[0],resources=args[1],fixture=args[2];
string tess=Path.Combine(AppContext.BaseDirectory,"OcrRuntime","tessdata"),lib=Path.Combine(AppContext.BaseDirectory,"OcrRuntime","win-x64","tesseract50.dll");
using var engine=new NativeTesseractOcr(tess,"chi_sim+eng",lib);
var service=new SmartBpNativeService(engine);
async Task<SmartBpEvidence> Read(string name){var sw=Stopwatch.StartNew();var e=await service.RecognizeBpAsync(new ExplicitFileFrameSource(Path.Combine(frames,name+".png")));Console.WriteLine($"REAL {name}: {e.Phase}, gate {BpStableEvidenceTracker.Classify(e).Kind}, ms={sw.ElapsedMilliseconds}");return e;}
PortableSharedDataService Match(){var m=new PortableSharedDataService(new Settings{Language=LanguageKey.zh_Hans},resources);m.CurrentGame.GameProgress=GameProgress.Game1FirstHalf;for(int i=0;i<4;i++)m.CurrentGame.SurPlayerList[i].Member.Name=new[]{"Alpha","Bravo","Charlie","Delta"}[i];m.CurrentGame.HunPlayer.Member.Name="Hunter";return m;}
BpSyncSlotState State(BpSlotCommitState s)=>s switch{BpSlotCommitState.CommittedCharacter=>BpSyncSlotState.CommittedCharacter,BpSlotCommitState.CommittedEmpty=>BpSyncSlotState.CommittedEmpty,_=>BpSyncSlotState.Pending};
BpSyncHost Snapshot(Game game){var s=game.BpSlotCommitState;var all=new List<BpSyncSlot>();for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(game.CurrentSurBannedList.Count,s.SurvivorBans.Length);i++)all.Add(new(SmartBpRecognitionRegion.RightTop,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(game.CurrentSurBannedList[i]),State(s.SurvivorBans[i])));
for(int i=0;i<PortableSmartBpSlotPolicy.AuthoritativeCount(game.CurrentHunBannedList.Count,s.HunterBans.Length);i++)all.Add(new(SmartBpRecognitionRegion.LeftTop,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(game.CurrentHunBannedList[i]),State(s.HunterBans[i])));
for(int i=0;i<4;i++)all.Add(new(SmartBpRecognitionRegion.LeftBottom,i,PortableSmartBpSlotPolicy.CanonicalSlotImage(game.SurPlayerList[i].Character),State(s.SurvivorPicks[i]),game.SurPlayerList[i].Member.Name));all.Add(new(SmartBpRecognitionRegion.RightBottom,0,PortableSmartBpSlotPolicy.CanonicalSlotImage(game.HunPlayer.Character),State(s.HunterPick),game.HunPlayer.Member.Name));return new(game.Guid,(int)game.GameProgress,"fixture",0,false,[],all);}
CoreCamp CampFor(SmartBpRecognitionRegion r)=>r is SmartBpRecognitionRegion.LeftTop or SmartBpRecognitionRegion.RightBottom?CoreCamp.Hun:CoreCamp.Sur;
string? Canonical(PortableCharacterSelectionService selection,SmartBpRecognitionRegion r,string raw){var c=selection.ResolveCharacterDetailed(raw,CampFor(r));return c.IsAutoApplySafe&&c.Score>=.9?c.Character?.ImageFileName:null;}
async Task<bool> Apply(PortableSharedDataService shared,PortableCharacterSelectionService selection,BpStableOperation op){
 var game=shared.CurrentGame;int i=op.Index;var camp=CampFor(op.Region);var r=selection.ResolveCharacterDetailed(op.Character,camp);
 if(!r.IsAutoApplySafe||r.Score<.9||r.Character is not {} character)return false;
 if(op.Region==SmartBpRecognitionRegion.LeftTop||op.Region==SmartBpRecognitionRegion.RightTop){var list=camp==CoreCamp.Sur?game.CurrentSurBannedList:game.CurrentHunBannedList;var states=camp==CoreCamp.Sur?game.BpSlotCommitState.SurvivorBans:game.BpSlotCommitState.HunterBans;if(!PortableSmartBpSlotPolicy.CanApplyPending(list[i],states[i])||list.Any(x=>x?.ImageFileName==character.ImageFileName))return false;await selection.BanCharacterAsync(camp,i,character,false);return true;}
 if(op.Region==SmartBpRecognitionRegion.LeftBottom){if(op.Phase is ("求生者选择角色中" or "求生者选择天赋中")){var matched=game.SurPlayerList.Select((p,j)=>(p,j)).Where(x=>SmartBpOcrTextResolver.NormalizeForMatch(x.p.Member.Name)==SmartBpOcrTextResolver.NormalizeForMatch(op.PlayerId??"")).ToArray();if(matched.Length!=1)return false;i=matched[0].j;}if(!PortableSmartBpSlotPolicy.CanApplyPending(game.SurPlayerList[i].Character,game.BpSlotCommitState.SurvivorPicks[i])||game.SurPlayerList.Any(p=>p.Character?.ImageFileName==character.ImageFileName))return false;await selection.SelectSurvivorAsync(i,character,false,false);return true;}
 if(!PortableSmartBpSlotPolicy.CanApplyPending(game.HunPlayer.Character,game.BpSlotCommitState.HunterPick))return false;await selection.SelectHunterAsync(character,false,false);return true;
}
async Task<IReadOnlyList<BpStableOperation>> Three(string name,BpStableEvidenceTracker? t=null){t??=new();var a=await Read(name);Check(t.Observe(a).Count==0,"first frame no writes "+name);var b=await Read(name);Check(t.Observe(b).Count==0,"second frame no writes "+name);var c=await Read(name);return t.Observe(c);}
using(var shared=Match()){
 var g=shared.CurrentGame;var sel=new PortableCharacterSelectionService(shared);int writes=0;sel.CharacterBanned+=(_,_)=>writes++;
 var weak=await Three("ban-hun");Check(weak.Count==0&&writes==0,"weak but visible BanHun names untouched");
 var left=await Three("ban-hun-reversed");Check(left.Count==1&&left[0].Index==0&&await Apply(shared,sel,left[0]),"safe actual BanHun first physical slot commits once");
 Check(writes==1&&g.BpSlotCommitState.HunterBans[0]==BpSlotCommitState.CommittedCharacter&&g.BpSlotCommitState.HunterBans[1]==BpSlotCommitState.Pending,"two-slot authoritative state after first position");
}
using(var shared=Match()){
 var g=shared.CurrentGame;var sel=new PortableCharacterSelectionService(shared);int writes=0;sel.CharacterBanned+=(_,_)=>writes++;
 var right=await Three("ban-hun-confirmable");Check(right.Count==1&&right[0].Index==1&&await Apply(shared,sel,right[0]),"safe actual BanHun second physical slot commits once");
 Check(writes==1&&g.BpSlotCommitState.HunterBans[0]==BpSlotCommitState.Pending&&g.BpSlotCommitState.HunterBans[1]==BpSlotCommitState.CommittedCharacter,"weak first slot remains pending");
 var t=new BpStableEvidenceTracker();var e=await Read("ban-hun-confirmable");t.Observe(e);t.Observe(e);foreach(var op in t.Observe(e)) Check(!await Apply(shared,sel,op),"restart cannot rewrite committed hunter ban");
}
using(var shared=Match()){
 var g=shared.CurrentGame;var sel=new PortableCharacterSelectionService(shared);int writes=0;sel.CharacterSelected+=(_,_)=>writes++;
 var tracker=new BpStableEvidenceTracker();var partial=await Three("pick-sur-partial",tracker);
 Check(partial.Count==1&&partial[0].Index==2&&await Apply(shared,sel,partial[0]),"partial survivor screenshot preserves physical slot 2 and commits");
 Check(g.BpSlotCommitState.SurvivorPicks[2]==BpSlotCommitState.CommittedCharacter&&g.BpSlotCommitState.SurvivorPicks.Where((_,i)=>i!=2).All(s=>s==BpSlotCommitState.Pending),"partial screenshot cannot shift other slots");
 var full=await Three("pick-sur",tracker);foreach(var op in full)await Apply(shared,sel,op);
 Check(full.Count==3&&writes==4&&g.BpSlotCommitState.SurvivorPicks.All(s=>s==BpSlotCommitState.CommittedCharacter),"full survivor pick adds three and no duplicate");
 var dist=new BpStableDistributionTracker();var a=await Read("distribution");Check(dist.Observe(a)==null&&dist.Observe(await Read("distribution"))==null,"distribution first two real frames no swap");
 var stable=dist.Observe(await Read("distribution"));Check(stable!=null,"full unique IDs and full role set stable");
 var plan=BpStableDistributionTracker.Plan(Snapshot(g),stable!,3,(r,n)=>Canonical(sel,r,n));
 Check(plan is {Operations.Count:1}&&plan.Operations[0].Kind==BpSyncOperationKind.SwapSurvivors,"exact actual screenshot two-player assignment swap only");
 foreach(var op in plan!.Operations){var projected=BpForceSyncPlanner.ProjectOperation(Snapshot(g),op);await sel.SwapSurvivorsAsync(op.OtherIndex!.Value,op.Index,false);Check(BpForceSyncPlanner.SameHost(projected,Snapshot(g)),"production Core swap matches projection");}
 Check(g.SurPlayerList[0].Character?.ImageFileName==Canonical(sel,SmartBpRecognitionRegion.LeftBottom,"画家")&&g.SurPlayerList[1].Character?.ImageFileName==Canonical(sel,SmartBpRecognitionRegion.LeftBottom,"记者"),"actual unique player identity fixed assignment");
 Check(dist.Observe(await Read("distribution"))==null,"duplicate distribution frame no swap");
 Check(BpStableDistributionTracker.Plan(Snapshot(g),stable!,4,(r,n)=>Canonical(sel,r,n))?.Operations.Count==0,"same complete assignment idempotent after restart");
 var locked=await Three("talent-sur");foreach(var op in locked)Check(!await Apply(shared,sel,op),"talent recovery cannot overwrite committed role");
 var missing=await Read("pick-sur-partial");Check(dist.Observe(missing)==null,"partial/non-distribution never swaps");
}
using(var shared=Match()){
 var sel=new PortableCharacterSelectionService(shared);var g=shared.CurrentGame;var ops=await Three("pick-hun");
 Check(ops.Count==1&&ops[0].Index==0&&await Apply(shared,sel,ops[0])&&g.BpSlotCommitState.HunterPick==BpSlotCommitState.CommittedCharacter,"actual PickHun writes one canonical role");
 var talent=await Three("talent-hun");Check(talent.Count==1&&!await Apply(shared,sel,talent[0]),"actual hunter talent stage cannot overwrite committed role");
}
using(var shared=Match()){
 var sel=new PortableCharacterSelectionService(shared);var g=shared.CurrentGame;await sel.CommitEmptySurvivorPickAsync(2,false);
 foreach(var op in await Three("pick-sur-partial"))Check(!await Apply(shared,sel,op),"explicit committed empty survivor protected from automatic screenshot");
 Check(g.BpSlotCommitState.SurvivorPicks[2]==BpSlotCommitState.CommittedEmpty,"explicit committed empty survives");
 var before=Snapshot(g);var score=g.MatchScore.GetHalf(g.GameProgress,false)?.Result;var map=g.PickedMap;var ban=g.BannedMap;var sur=g.SurTeam;var hun=g.HunTeam;
 foreach(var scene in new[]{"map","swap","rules","waiting","post"}){var e=await Read(scene);var t=new BpStableEvidenceTracker();t.Observe(e);t.Observe(e);Check(t.Observe(e).Count==0&&BpForceSyncPlanner.Build(Snapshot(g),e,9,(r,n)=>Canonical(sel,r,n)).Operations.Count==0,"actual non-BP scene blocks auto and force "+scene);if(scene=="post")Check(t.Gate.Stop,"actual post BP scene requests stop");}
 var table=await service.RecognizePostGameAsync(new ExplicitFileFrameSource(Path.Combine(fixture,"synthetic-table.png")));
 Check(table.Table.Rows.Count==5&&table.Table.Rows.SelectMany(x=>x.Values).SequenceEqual(Enumerable.Range(1,5).SelectMany(r=>Enumerable.Range(1,5).Select(c=>$"{r}{c}"))),"real post game table five names and 25 cells");
 var rows=table.Table.Rows.ToArray();for(int i=0;i<4;i++)MatchDataActions.ApplyStats(g.SurPlayerList[i].Data,false,rows[i].Values);MatchDataActions.ApplyStats(g.HunPlayer.Data,true,rows[4].Values);
 Check(g.SurPlayerList[0].Data.DecodingProgress=="11"&&g.SurPlayerList[3].Data.ContainmentTime=="45"&&g.HunPlayer.Data.RemainingCipher=="51"&&g.HunPlayer.Data.Knockdowns=="55","production explicit row assignment updates correct stat fields");
 Check(BpForceSyncPlanner.SameHost(before,Snapshot(g))&&g.MatchScore.GetHalf(g.GameProgress,false)?.Result==score&&g.PickedMap==map&&g.BannedMap==ban&&ReferenceEquals(g.SurTeam,sur)&&ReferenceEquals(g.HunTeam,hun),"OCR never changes score, map, side, progress or BP during postgame");
}
Console.WriteLine($"TOTAL {pass} PASS {fail} FAIL");return fail>0?1:0;
