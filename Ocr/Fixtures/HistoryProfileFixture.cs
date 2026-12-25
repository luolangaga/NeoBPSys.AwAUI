using NeoBPSys.AwAUI.Ocr;
internal static class HistoryProfileFixture
{
  static OcrTextLine L(string s)=>new(s,1,new(40,20,60,20),70,30,"synthetic fixture");
  static SmartBpEvidence F(string phase,SmartBpRecognitionRegion region,string? name=null,SmartBpRecognizedSlotState state=SmartBpRecognizedSlotState.Selected)
  {
    var map=new Dictionary<SmartBpRecognitionRegion,SmartBpOcrParsedRegionResult>();
    foreach(var key in new[]{SmartBpRecognitionRegion.LeftTop,SmartBpRecognitionRegion.RightTop,SmartBpRecognitionRegion.LeftBottom,SmartBpRecognitionRegion.RightBottom})
      map[key]=new(){Result=new(){Slots=[new(){Index=0,CharacterName=key==region&&name!=null?name:"未选择",SlotState=key==region&&name!=null?state:SmartBpRecognizedSlotState.Unknown,RecognitionConfidence=key==region&&name!=null?.98:0,IsAutoApplySafe=key==region&&name!=null}]}};
    return new(phase,map,new Dictionary<SmartBpRecognitionRegion,OcrTextBlockResult>{[SmartBpRecognitionRegion.PhaseTop]=new([L(phase)],phase)},[]);
  }
  public static void Test(Action<bool,string> check)
  {
     var t=DateTimeOffset.UtcNow;var frame=new OcrFrame(20,20,Enumerable.Range(0,400).Select(x=>(byte)x).ToArray());
     var ring=new BpHistoricalFrameReview(8,900);
     var workflow=new[]{new BpWorkflowStep(0,SmartBpRecognitionRegion.RightTop,[0]),new BpWorkflowStep(1,SmartBpRecognitionRegion.LeftBottom,[0])};
     for(int i=0;i<3;i++)ring.Add(frame,F("屏蔽求生者",SmartBpRecognitionRegion.RightTop,"记者"),t.AddSeconds(i));
     long seq=ring.Add(frame,F("选择求生者",SmartBpRecognitionRegion.LeftBottom,"调香师"),t.AddSeconds(3));
     var report=ring.Review(workflow,0,seq,(_,_)=>true);
     check(report.TargetStep==1&&report.Candidates.Single().Operation.Character=="记者","historical selected three earlier frames recover pending slot");
     check(ring.Review(workflow,0,seq,(_,_)=>false).Candidates.Count==0,"history does not overwrite committed slot");
     check(ring.Snapshot().Count==4&&ring.Snapshot().Count(x=>x.Raw!=null)==2,"bounded raw frame budget preserves evidence metadata");
     var explicitEmpty=F("选择求生者",SmartBpRecognitionRegion.LeftBottom,"调香师");
     explicitEmpty.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots[0].SlotState=SmartBpRecognizedSlotState.Empty;
     seq=ring.Add(frame,explicitEmpty,t.AddSeconds(4));check(ring.Review(workflow,0,seq,(_,_)=>true).Candidates.Count==0,"current explicit empty vetoes historical candidate");
     var conflict=new BpHistoricalFrameReview();for(int i=0;i<3;i++)conflict.Add(frame,F("屏蔽求生者",SmartBpRecognitionRegion.RightTop,"记者"),t.AddSeconds(i));
     conflict.Add(frame,F("屏蔽求生者",SmartBpRecognitionRegion.RightTop,"画家"),t.AddSeconds(3));seq=conflict.Add(frame,F("选择求生者",SmartBpRecognitionRegion.LeftBottom,"调香师"),t.AddSeconds(4));
     check(conflict.Review(workflow,0,seq,(_,_)=>true).Candidates.Count==0,"later conflicting historical character veto");
     var profile=SmartBpNativeService.ReadDefaultLayout();SmartBpRegionProfileCodec.Validate(profile);var clone=SmartBpRegionProfileCodec.Clone(profile);
     string key=SmartBpRegionProfileCodec.Id(SmartBpRecognitionRegion.RightTop);clone.Regions[key]=SmartBpRegionProfileCodec.Edit(clone.Regions[key],.99,.99,.30,.40);
     check(clone.Regions[key].X+.30<=1.000001&&clone.Regions[key].Y+.40<=1.000001&&profile.Regions[key].X!=clone.Regions[key].X,"region resize clamps within image, clone independent");
     string dir=Path.Combine(Path.GetTempPath(),"NeoBpRegionFixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
     string path=Path.Combine(dir,"profile.json");
     try{
       SmartBpRegionProfileCodec.SaveNew(path,clone);var read=SmartBpRegionProfileCodec.ReadFile(path);
       check(read.Regions.Count==7&&read.Regions[key].X==clone.Regions[key].X,"profile roundtrip seven regions");
       try{SmartBpRegionProfileCodec.SaveNew(path,clone);check(false,"non-overwriting profile save");}catch(IOException){check(true,"non-overwriting profile save");}
       clone.Regions.Remove(key);try{SmartBpRegionProfileCodec.Validate(clone);check(false,"reject missing region");}catch(InvalidDataException){check(true,"reject missing region");}
     }finally{if(File.Exists(path))File.Delete(path);Directory.Delete(dir);}
     var lifecycle=new SmartBpLifecycleStatusDetector();
     check(lifecycle.Detect([L("即将进入区域选择")]).Category==SmartBpLifecycleCategory.TransitionToAreaSelection,"original lifecycle exact transition");
     check(lifecycle.Detect([L("监管者天赋特质调整")]).Category==SmartBpLifecycleCategory.HunterTalentAdjust,"original lifecycle talent status");
     check(SmartBpPostBpStatusDetector.Detect([L("等待游戏开始")]).IsPostBp,"original post-BP status");
     check(!SmartBpPostBpStatusDetector.Detect([L("记者")]).IsPostBp,"post-BP false positive rejection");
     var sheet=SmartBpOcrContactSheetBuilder.Build(frame,profile,[SmartBpRecognitionRegion.LeftTop,SmartBpRecognitionRegion.RightTop]);
     var mapping=sheet.Regions[1];var mappedLine=new OcrTextLine("actual mapping fixture",1,new(mapping.SheetRect.X+1,mapping.SheetRect.Y+1,2,2),mapping.SheetRect.X+2,mapping.SheetRect.Y+2,"mapping fixture");
     var blankLine=new OcrTextLine("padding",1,new(1,sheet.Regions[0].SheetRect.Bottom+5,1,1),1,sheet.Regions[0].SheetRect.Bottom+5,"mapping fixture");
     var mapped=SmartBpOcrContactSheetMapper.MapLinesToRegions(new OcrTextBlockResult([mappedLine,blankLine],"","fixture"),sheet.Regions,out int unmapped);
     check(unmapped==1&&mapped[mapping.Region].Lines.Single().BoundingBox.X==1&&mapped[mapping.Region].Lines.Single().BoundingBox.Y==1,"original contact sheet drops padding and remaps coordinates");
     check(sheet.Frame.Gray[mapping.SheetRect.Y*sheet.Frame.Width]==frame.Gray[mapping.OriginalRect.Y*frame.Width+mapping.OriginalRect.X],"contact sheet copies actual crop pixels");
     var snap=SmartBpBusinessStateFormatter.FromEvidence(F("屏蔽求生者",SmartBpRecognitionRegion.RightTop,"记者"));
     var restored=SmartBpBusinessStateParser.Parse(SmartBpBusinessStateFormatter.Serialize(snap));
     check(restored.BannedSur.Count==4&&restored.BannedHun.Count==2&&restored.PickedSur.Count==4&&restored.BannedSur[0].CharacterName=="记者","original business snapshot exact shape roundtrip");
     check(!restored.BannedSur[0].IsAutoApplySafe&&restored.BannedSur[0].SlotState==SmartBpRecognizedSlotState.Unknown,"imported snapshot cannot masquerade as live evidence");
     restored.BannedSur[1].Index=0;try{SmartBpBusinessStateParser.NormalizeAndValidate(restored);check(false,"duplicate snapshot slot rejected");}catch(InvalidDataException){check(true,"duplicate snapshot slot rejected");}
     var markerPixels=new byte[64*48];for(int y=22;y<25;y++)for(int x=24;x<40;x++)markerPixels[y*64+x]=255;
     check(GameDataCellVisualAnalyzer.TryLocateText(new OcrFrame(64,48,markerPixels),out _,out var empty)&&empty,"visual analyzer detects centered short empty dash");
     var onePixels=new byte[64*48];for(int y=9;y<38;y++)for(int x=31;x<34;x++)onePixels[y*64+x]=255;
     for(int y=9;y<15;y++)for(int x=26;x<34;x++)onePixels[y*64+x]=255;
     check(GameDataCellVisualAnalyzer.TryDetectDigitOne(new OcrFrame(64,48,onePixels),out var one)&&one!.Confidence<=.82,"visual analyzer detects tall stroke with bounded evidence score");
     check(GameDataCellOcrCandidateSelector.Select([new("shape","1",.82,"OpenCV/shape")])==null,"visual-only evidence never fills numeric cell");
     var roundtrip=OcrFrame.Decode(OcrFramePreview.Encode(frame));check(roundtrip.Gray.SequenceEqual(frame.Gray),"in-memory historical grayscale PNG roundtrip");
  }
}
