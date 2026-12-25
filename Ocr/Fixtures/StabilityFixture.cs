using NeoBPSys.AwAUI.Ocr;
internal static class StabilityFixture
{
 public static void Test(Action<bool,string> check)
 {
   static OcrTextLine L(string s,double c=1)=>new(s,c,new Rect(60,20,30,20),75,30,"temporal fixture");
   SmartBpEvidence F(string phase="屏蔽求生者",string name="记者", double conf=1,string? status=null,SmartBpRecognizedSlotState state=SmartBpRecognizedSlotState.Selected, bool duplicate=false, bool safe=true)
   {
      var slot=new SmartBpRecognizedPlayerCharacterSlot{Index=0,CharacterName=name,SlotState=state,IsAutoApplySafe=safe,RecognitionConfidence=conf};
      var list=new List<SmartBpRecognizedPlayerCharacterSlot>{slot};
      if(duplicate)list.Add(new(){Index=1,CharacterName=name,SlotState=state,IsAutoApplySafe=safe,RecognitionConfidence=conf});
      var extraction=new SmartBpOcrParsedRegionResult{Result=new(){Slots=list}};
      var text=new Dictionary<SmartBpRecognitionRegion,OcrTextBlockResult>{[SmartBpRecognitionRegion.PhaseTop]=new([L(phase)],phase)};
      if(status!=null)text.Add(SmartBpRecognitionRegion.TopCenterStatus,new([L(status)],status));
      return new(phase,new Dictionary<SmartBpRecognitionRegion,SmartBpOcrParsedRegionResult>{{SmartBpRecognitionRegion.RightTop,extraction},{SmartBpRecognitionRegion.LeftTop,extraction},{SmartBpRecognitionRegion.LeftBottom,extraction},{SmartBpRecognitionRegion.RightBottom,extraction}},text,[]);
   }
   var tracker=new BpStableEvidenceTracker();
   check(tracker.Observe(F()).Count==0&&tracker.Observe(F()).Count==0,"stable frame debounce first two");
   check(tracker.Observe(F()).Single() is {Index:0,Character:"记者",Region:SmartBpRecognitionRegion.RightTop},"stable third frame emits one matching regional operation");
   check(tracker.Observe(F()).Count==0,"stable no repeated writes");
   check(tracker.Observe(F(state:SmartBpRecognizedSlotState.Unknown)).Count==0&&tracker.Observe(F(state:SmartBpRecognizedSlotState.Empty)).Count==0,"unknown/empty cannot clear");
   var t=new BpStableEvidenceTracker();t.Observe(F());t.Observe(F());t.Observe(F(name:"画家"));
   check(t.Observe(F()).Count==0&&t.Observe(F()).Count==0&&t.Observe(F()).Count==1,"conflicting one frame resets count");
   t=new();t.Observe(F());t.Observe(F());t.Observe(F(status:"规则设置"));check(t.Gate.Kind==BpGateKind.Rules&&t.Observe(F()).Count==0,"rule dialog blocks and resets");
   t=new();for(int i=0;i<5;i++)check(t.Observe(F(status:"对局中")).Count==0&&t.Gate.Stop,"post-BP stop gate "+i);
   t=new();for(int i=0;i<3;i++)check(t.Observe(F(conf:.70)).Count==0,"weak character excluded "+i);
   t=new();for(int i=0;i<3;i++)check(t.Observe(F(duplicate:true)).Count==0,"duplicate character slots excluded "+i);
   t=new();t.Observe(F());t.Observe(F());check(t.Observe(F(phase:"屏蔽监管者")).Count==0&&t.Observe(F(phase:"屏蔽监管者")).Count==0&&t.Observe(F(phase:"屏蔽监管者")).Single().Region==SmartBpRecognitionRegion.LeftTop,"stage changes cannot leak previous phase counts");
 }
}
