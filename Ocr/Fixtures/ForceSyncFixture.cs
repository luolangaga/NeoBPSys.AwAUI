using NeoBPSys.AwAUI.Ocr;
internal static class ForceSyncFixture
{
  static readonly SmartBpRecognitionRegion S=SmartBpRecognitionRegion.RightTop,H=SmartBpRecognitionRegion.LeftTop,P=SmartBpRecognitionRegion.LeftBottom,Q=SmartBpRecognitionRegion.RightBottom;
  static BpSyncHost Host()
  {
    var slots=new List<BpSyncSlot>();for(int i=0;i<4;i++)slots.Add(new(S,i,i==0?"医生":null,i==0?BpSyncSlotState.CommittedCharacter:BpSyncSlotState.Pending));
    for(int i=0;i<2;i++)slots.Add(new(H,i,null,BpSyncSlotState.Pending));
    for(int i=0;i<4;i++)slots.Add(new(P,i,i==0?"A":i==1?"B":null,i<2?BpSyncSlotState.CommittedCharacter:BpSyncSlotState.Pending,$"Player{i}"));
    slots.Add(new(Q,0,null,BpSyncSlotState.Pending,"Hunter"));
    return new(Guid.NewGuid(),1,"home-away",1,true,
      [new(0,BpSyncAction.BanSur,[0,1]),new(1,BpSyncAction.BanHun,[0]),new(2,BpSyncAction.BanSur,[2,3]),new(3,BpSyncAction.PickSur,[0,1,2,3]),new(4,BpSyncAction.DistributeChara,[0,1,2,3]),new(5,BpSyncAction.PickSurTalent,[0,1,2,3]),new(6,BpSyncAction.PickHun,[0]),new(7,BpSyncAction.PickHunTalent,[0])],slots);
  }
  static SmartBpRecognizedPlayerCharacterSlot Slot(int i,string name,SmartBpRecognizedSlotState state=SmartBpRecognizedSlotState.Selected,string? id=null,double confidence=.97)=>new(){Index=i,CharacterName=name,PlayerId=id,RecognitionConfidence=confidence,IsAutoApplySafe=confidence>=.9,SlotState=state};
  static SmartBpEvidence Evidence(string phase,params (SmartBpRecognitionRegion Region,SmartBpRecognizedPlayerCharacterSlot[] Slots)[] parts)
  {
    var map=parts.ToDictionary(p=>p.Region,p=>new SmartBpOcrParsedRegionResult{Result=new(){Slots=p.Slots.ToList()}});
    return new(phase,map,new Dictionary<SmartBpRecognitionRegion,OcrTextBlockResult>{[SmartBpRecognitionRegion.PhaseTop]=new([new OcrTextLine(phase,.99,new Rect(10,5,30,10),25,10,"replay")],phase)},[]);
  }
  static string? Canonical(SmartBpRecognitionRegion r,string s)=>s=="unresolved"?null:s;
  public static void Test(Action<bool,string> check)
  {
    var h=Host();
    var evidence=Evidence("选择求生者",(S,[Slot(0,"记者"),Slot(1,"未选择",SmartBpRecognizedSlotState.Empty),Slot(2,"未选择",SmartBpRecognizedSlotState.Unknown)]),(H,[Slot(0,"红蝶")]),(P,[Slot(0,"A"),Slot(2,"C"),Slot(3,"D",confidence:.76)]));
    var plan=BpForceSyncPlanner.Build(h,evidence,17,Canonical);
    check(plan.Operations.Count==4&&plan.Operations.Select(x=>x.Region).SequenceEqual(new[]{S,S,H,P}),"force sync original BanSur/BanHun/PickSur ordering");
    check(plan.Operations[0] is {Before:"医生",After:"记者",BeforeState:BpSyncSlotState.CommittedCharacter},"force preview includes committed correction");
    check(plan.Operations[1] is {Kind:BpSyncOperationKind.CommitEmpty,Index:1},"explicit empty permitted only earlier completed workflow position");
    check(!plan.Operations.Any(x=>x.Region==P&&x.Index==3)&&!plan.Operations.Any(x=>x.Region==S&&x.Index==2),"unknown/low evidence never applied");
    check(plan.TargetGuidanceStep==3,"resolve host guidance after projected operations");
    var expected=h;foreach(var op in plan.Operations)expected=BpForceSyncPlanner.ProjectOperation(expected,op);
    check(expected.Slots.Single(x=>x.Region==S&&x.Index==1).State==BpSyncSlotState.CommittedEmpty&&expected.Slots.Single(x=>x.Region==P&&x.Index==2).Character=="C","actual projected replay preserves explicit state");
    check(!BpForceSyncPlanner.SameHost(h,h with{GameId=Guid.NewGuid()})&&!BpForceSyncPlanner.SameHost(h,h with{Progress=2})&&!BpForceSyncPlanner.SameHost(h,h with{TeamIdentity="swapped"})&&!BpForceSyncPlanner.SameHost(h,h with{GuidanceStep=2}),"stale GUID/progress/team/guidance reject plan");
    try{BpForceSyncPlanner.ProjectOperation(expected,plan.Operations[0]);check(false,"already changed slot rejects stale operation");}catch(InvalidDataException){check(true,"already changed slot rejects stale operation");}
    var early=BpForceSyncPlanner.Build(h,Evidence("屏蔽求生者",(S,[Slot(1,"未选择",SmartBpRecognizedSlotState.Empty)])),21,Canonical);check(early.Operations.Count==0,"empty in active stage cannot remove slot");
    var dist=BpForceSyncPlanner.Build(h with{GuidanceStep=3},Evidence("求生者选择角色中",(P,[Slot(0,"A",id:"Player1"),Slot(1,"B",id:"Player0"),Slot(2,"C",id:"unmatched") ])),22,Canonical);
    check(dist.Operations.Count==1&&dist.Operations[0] is {Kind:BpSyncOperationKind.SwapSurvivors,Index:0,OtherIndex:1},"distribution visual index ignored; exact player IDs produce swap");
    var after=BpForceSyncPlanner.ProjectOperation(h with{GuidanceStep=3},dist.Operations[0]);
    check(after.Slots.Single(x=>x.Region==P&&x.Index==0).Character=="B"&&after.Slots.Single(x=>x.Region==P&&x.Index==1).Character=="A","distribution swap actual projection consistent");
    var duplicate=BpForceSyncPlanner.Build(h,Evidence("求生者选择角色中",(P,[Slot(1,"B",id:"Player0"),Slot(3,"C",id:"Player0")])),23,Canonical);
    check(duplicate.Operations.Count==0,"conflicting player IDs reject all assignments");
    var reserved=BpForceSyncPlanner.Build(h,Evidence("选择求生者",(P,[Slot(2,"A")])),24,Canonical);check(reserved.Operations.Count==0,"duplicate projected survivor role rejected");
    check(BpForceSyncPlanner.MapPhase("求生者选择天赋中")==BpSyncAction.PickSurTalent&&BpForceSyncPlanner.MapPhase("监管者选择天赋中")==BpSyncAction.PickHunTalent&&BpForceSyncPlanner.MapPhase("选择监管者")==BpSyncAction.PickHun,"original talent and hunter phase mappings");
    var post=BpForceSyncPlanner.Build(h,Evidence("对局中",(S,[Slot(0,"记者")])),25,Canonical);check(post.Operations.Count==0&&post.TargetGuidanceStep==null,"post-BP no force-sync");
  }
}
