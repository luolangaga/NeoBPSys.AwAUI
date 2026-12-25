using NeoBPSys.AwAUI.Ocr;
int pass=0,fail=0;
void Check(bool result,string name){if(result){pass++;Console.WriteLine("PASS "+name);}else{fail++;Console.WriteLine("FAIL "+name);}}
OcrTextLine L(string t,double x,double y,double conf=1)=>new(t,conf,new((int)x-20,(int)y-10,40,20),x,y,"fixture");
var lines=new List<OcrTextLine>();
for(var row=0;row<5;row++)
{
 int y=40+row*100;
 lines.Add(L($"玩家{row}(角色{row})",80,y));
 lines.Add(L("130",100,y+42));
 for(var c=0;c<5;c++)lines.Add(L($"{row}{c+1}",250+c*110,y+35+(c%2==0?2:-2)));
}
var parsed=GameDataTableOcrParser.Parse(lines.OrderByDescending(x=>x.CenterX).ThenByDescending(x=>x.CenterY).ToArray());
Check(parsed.Rows.Count==5,"upstream shuffled row count");
Check(parsed.Rows.SelectMany(x=>x.Values).SequenceEqual(Enumerable.Range(0,5).SelectMany(r=>Enumerable.Range(1,5).Select(c=>$"{r}{c}"))),"upstream shuffled values");
Check(parsed.Diagnostics.Any(t=>t.Contains("ignored name-column text")),"upstream ignores talent numbers");
parsed=GameDataTableOcrParser.Parse([L("无角色括号",80,40),L("玩家(角色)",80,140),L("7",250,174),L("8",250,175),L("2",360,174),L("3",470,174),L("4",580,174),L("5",690,174)]);
Check(parsed.Rows.Count==1&&parsed.Rows[0].Values.SequenceEqual(new[]{"7","2","3","4","5"}),"upstream duplicate values");
parsed=GameDataTableOcrParser.Parse([L("玩家甲(记者)",80,140),L("91%",250,174),L("3",470,174),L("46",690,174)]);
Check(parsed.Rows.Count==1&&!parsed.Rows[0].HasAllDataColumns&&parsed.Rows[0].Values.SequenceEqual(new[]{"91","","3","","46"}),"upstream preserves missing columns");
Check(GameDataCellOcrCandidateSelector.NormalizeNumericText("１")=="1","numeric Unicode");
Check(GameDataCellOcrCandidateSelector.NormalizeNumericText("205%")=="205","numeric percent");
Check(GameDataCellOcrCandidateSelector.Select([new("orig","1",.72,"test"),new("contrast","I",.76,"test"),new("threshold","丨",.7,"test")]) is {Value:"1",SupportCount:3},"upstream independent variants");
Check(GameDataCellOcrCandidateSelector.Select([new("orig","1r",.99,"test"),new("contrast","背景",.99,"test")]) is null,"upstream unsafe noise rejected");
Check(GameDataCellOcrCandidateSelector.Select([new("orig","14",.94,"test")]) is {Value:"14"},"upstream safe high confidence");
var diags=new List<string>();
Check(SmartBpOcrPhaseClassifier.Classify([L("屏蔽求生者",900,50)],1000,diags).Phase=="屏蔽求生者","phase right side");
Check(SmartBpOcrPhaseClassifier.Classify([L("禁用监管者",100,50)],1000,diags).Phase=="屏蔽监管者","phase left synonym");
Check(SmartBpOcrPhaseClassifier.Classify([L("屏蔽求生者",100,50)],1000,diags).Phase=="未知","phase wrong-side rejection");
var resolver=SmartBpOcrTextResolver.FromEmbeddedCatalog();
Check(resolver.ResolveCharacterFromLine("记者",Camp.Sur,0).IsAutoApplySafe,"canonical character exact");
Check(resolver.ResolveCharacterFromLine("记者",Camp.Hun,0).ResolvedCharacterName is null,"opposite-camp veto");
var parser=new SmartBpOcrRegionParser(resolver);
var bp=parser.ParseDetailed(SmartBpRecognitionRegion.RightTop,[L("记者",190,50),L("画家",570,50)],regionWidth:1000);
Check(bp.Result.Slots.Count==4&&bp.Result.Slots[0].CharacterName=="记者"&&bp.Result.Slots[2].CharacterName=="画家"&&bp.Result.Slots[1].SlotState==SmartBpRecognizedSlotState.Unknown,"fixed slots, missing slot not shifted");
Check(SmartBpNativeService.ReadDefaultLayout().Regions.Count==7,"original 7 OCR regions");
StabilityFixture.Test(Check);HistoryProfileFixture.Test(Check);ForceSyncFixture.Test(Check);
if(args.Contains("--capture-self")) WindowCaptureFixture.Test(Check);
if(args.Length==2&&args[0]=="--wgc-self") WindowCaptureFixture.Test(Check,args[1]);
if(args.Length>=2&&!args[0].StartsWith("--"))
{
 using var engine=new NativeTesseractOcr(args[0],"chi_sim+eng",args.Length>2?args[2]:null);
 var service=new SmartBpNativeService(engine);
 var folder=args[1];
 var frame=await OcrFrame.LoadExplicitFileAsync(Path.Combine(folder,"synthetic-ban.png"));
 var real=await service.RecognizeBpAsync(frame);
 Console.WriteLine("REAL-BP phase="+real.Phase);
 foreach(var pair in real.Text)Console.WriteLine("REAL "+pair.Key+" "+pair.Value.FullText.Replace("\n","|"));
 foreach(var slot in real.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots) Console.WriteLine($"REAL SLOT {slot.Index} {slot.CharacterName} safe={slot.IsAutoApplySafe} {slot.RecognitionConfidence}");
 Check(real.Phase=="屏蔽求生者","native real generated Chinese BP phase");
 Check(real.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots.Any(s=>s.CharacterName=="画家"),"native real generated Chinese character");
 var centered=await service.RecognizeBpAsync(new ExplicitFileFrameSource(Path.Combine(folder,"synthetic-ban-centered.png")));
 Console.WriteLine("CENTERED "+string.Join("|",centered.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots.Select(x=>x.CharacterName)));
 Check(centered.Phase=="屏蔽求生者","native centered phase");
 Check(centered.Regions[SmartBpRecognitionRegion.RightTop].Result.Slots.Select(x=>x.CharacterName).SequenceEqual(new[]{"记者","画家","魔术师","调香师"}),"native centered 4 character slots");
 var png=await OcrFrame.LoadExplicitFileAsync(Path.Combine(folder,"synthetic-table.png"));
 var bmp=await OcrFrame.LoadExplicitFileAsync(Path.Combine(folder,"synthetic-table.bmp"));
 Check(png.Gray.SequenceEqual(bmp.Gray),"PNG/BMP grayscale parity");
 var actual=await service.RecognizePostGameAsync(png);Console.WriteLine("REAL TABLE ROWS "+actual.Table.Rows.Count);
 foreach(var r in actual.Table.Rows)Console.WriteLine($"REAL ROW {r.PlayerName}({r.CharacterName}) {string.Join(",",r.Values)}");
 Check(actual.Table.Rows.Count>=4,"native real generated table rows");
 Check(actual.Table.Rows.SelectMany(r=>r.Values).Any(v=>v=="11"),"native real numeric table evidence");
 if(args.Length>3)
 {
  foreach(var p in Directory.EnumerateFiles(args[3],"*.png").Order())
  {
   try{var r=await service.RecognizeBpAsync(new ExplicitFileFrameSource(p));Console.WriteLine($"UPSTREAM REAL {Path.GetFileName(p)}: phase={r.Phase}; left-top={r.Text[SmartBpRecognitionRegion.LeftTop].FullText.Replace("\n","|")}; right-top={r.Text[SmartBpRecognitionRegion.RightTop].FullText.Replace("\n","|")}");}
   catch(Exception e){Console.WriteLine($"UPSTREAM FAILED {Path.GetFileName(p)}: {e.Message}");}
  }
 }
}
if(args.Length==2&&args[0]=="--rapid-self")
{
  var profile=RapidNativeModelCatalog.Read().Single(p=>p.Bundled);
  Console.WriteLine("MODEL FILES "+string.Join("|",RapidNativeModelCatalog.Verify(profile,null)));
  using var engine=new NativeRapidOcr(profile);
  var service=new SmartBpNativeService(engine);
  var frame=await OcrFrame.LoadExplicitFileAsync(Path.Combine(args[1],"synthetic-table.png"));
  var sw=System.Diagnostics.Stopwatch.StartNew();var raw=await engine.RecognizeAsync(frame);Console.WriteLine("PIPE-CPU ms="+sw.ElapsedMilliseconds+" "+raw.FullText.Replace("\n","|"));
  Check(raw.Lines.Count>=30,"Rapid pipe actual lines");
  sw.Restart();var repeat=await engine.RecognizeAsync(frame);Console.WriteLine("REPEAT ms="+sw.ElapsedMilliseconds);Check(ReferenceEquals(raw,repeat),"Rapid same frame reused");
  sw.Restart();var actual=await service.RecognizePostGameAsync(frame);Console.WriteLine("TABLE ms="+sw.ElapsedMilliseconds);
  foreach(var row in actual.Table.Rows)Console.WriteLine($"RAPID ROW {row.PlayerName}({row.CharacterName}) {string.Join(",",row.Values)}");
  Check(actual.Table.Rows.Count==5,"Rapid exact rows");
  Check(actual.Table.Rows.SelectMany(x=>x.Values).SequenceEqual(Enumerable.Range(1,5).SelectMany(r=>Enumerable.Range(1,5).Select(c=>$"{r}{c}"))),"Rapid exact 25 numerical cells");
  var expected=Enumerable.Range(0,5).Select(i=>"Player"+i).ToArray();Check(actual.Table.Rows.Select(x=>x.PlayerName).Order().SequenceEqual(expected),"Rapid exact five Latin names");
  Check(raw.Lines.All(x=>x.Confidence>=0&&x.Confidence<=1),"Rapid confidence bounded");
}
Console.WriteLine($"TOTAL {pass} PASS {fail} FAIL");
return fail>0?1:0;
