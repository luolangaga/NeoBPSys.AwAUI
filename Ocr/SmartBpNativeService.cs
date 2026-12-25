using System.Text.Json;

namespace NeoBPSys.AwAUI.Ocr;

/// <summary>Only an explicit selected file or window provider is permitted. No automatic desktop scanning.</summary>
public interface ISelectedFrameSource
{
    string SourceDisplayName {get;}
    Task<OcrFrame> CaptureSelectedAsync(CancellationToken cancellationToken=default);
}
public sealed record ExplicitFileFrameSource(string AbsolutePath) : ISelectedFrameSource
{
    public string SourceDisplayName=>Path.GetFileName(AbsolutePath);
    public Task<OcrFrame> CaptureSelectedAsync(CancellationToken cancellationToken=default)=>OcrFrame.LoadExplicitFileAsync(AbsolutePath,cancellationToken);
}

public sealed record SmartBpEvidence(string Phase, IReadOnlyDictionary<SmartBpRecognitionRegion,SmartBpOcrParsedRegionResult> Regions,
    IReadOnlyDictionary<SmartBpRecognitionRegion,OcrTextBlockResult> Text, IReadOnlyList<string> Diagnostics);
public sealed record PostGameRecognition(GameDataTableParseResult Table,IReadOnlyList<OcrTextLine> Lines,string Provider);

/// <summary>Local BP and post-match OCR, reusing original region semantics and parser logic.</summary>
public sealed class SmartBpNativeService
{
    private readonly ILocalOcr _engine;
    private readonly SmartBpOcrRegionParser _parser;
    private readonly ISmartBpOcrTextResolver _resolver;
    private readonly SmartBpRecognitionLayoutProfile _layout;
    readonly Dictionary<SmartBpRecognitionRegion,(int W,int H,string Hash,OcrTextBlockResult Evidence)> regionCache=[];
    public int RegionCacheHits {get;private set;}
    public SmartBpNativeService(ILocalOcr engine,ISmartBpOcrTextResolver? resolver=null,SmartBpRecognitionLayoutProfile? layout=null)
    {
       _engine=engine??throw new ArgumentNullException(nameof(engine));
       _resolver=resolver??SmartBpOcrTextResolver.FromEmbeddedCatalog();_parser=new(_resolver);
       _layout=layout??ReadDefaultLayout();
    }
    public static SmartBpRecognitionLayoutProfile ReadDefaultLayout()
    {
      using var stream=typeof(SmartBpNativeService).Assembly.GetManifestResourceStream("NeoBPSys.Ocr.Assets.BpRecognitionLayoutProfile.json")
        ??throw new InvalidOperationException("Original SmartBP profile not embedded.");
      // Explicit parsing avoids reflection-based serializers under Native AOT.
      using var doc=JsonDocument.Parse(stream);
      var root=doc.RootElement;
      var p=new SmartBpRecognitionLayoutProfile
      {
        SchemaVersion=root.GetProperty("SchemaVersion").GetInt32(),
        Id=root.GetProperty("Id").GetString()!,
        BaseAspectRatio=root.GetProperty("BaseAspectRatio").GetString()!
      };
      foreach(var e in root.GetProperty("Regions").EnumerateObject())
      {
        var v=e.Value; var r=new SmartBpRecognitionRegionRect{X=v.GetProperty("X").GetDouble(),Y=v.GetProperty("Y").GetDouble(),Width=v.GetProperty("Width").GetDouble(),Height=v.GetProperty("Height").GetDouble()};
        ValidateRegion(r);p.Regions.Add(e.Name,r);
      }
      return p;
    }
    static void ValidateRegion(SmartBpRecognitionRegionRect r)
    {
      if(!double.IsFinite(r.X+r.Y+r.Width+r.Height)||r.X<0||r.Y<0||r.Width<=0||r.Height<=0||r.X+r.Width>1.000001||r.Y+r.Height>1.000001)
        throw new InvalidDataException("Invalid normalized OCR region.");
    }
    private Rect Region(OcrFrame frame,SmartBpRecognitionRegion region)
    {
      if(!_layout.Regions.TryGetValue(SmartBpOcrBpRecognitionService.ToRegionId(region),out var r))throw new InvalidDataException($"Missing OCR region {region}");
      ValidateRegion(r);
      int x=Math.Clamp((int)Math.Floor(frame.Width*r.X),0,frame.Width-1),y=Math.Clamp((int)Math.Floor(frame.Height*r.Y),0,frame.Height-1);
      int right=Math.Clamp((int)Math.Ceiling(frame.Width*(r.X+r.Width)),x+1,frame.Width), bottom=Math.Clamp((int)Math.Ceiling(frame.Height*(r.Y+r.Height)),y+1,frame.Height);
      return new(x,y,right-x,bottom-y);
    }
    public async Task<SmartBpEvidence> RecognizeBpAsync(ISelectedFrameSource source, SmartBpOcrFieldParseContext? context=null,CancellationToken token=default)
    {
      var frame=await source.CaptureSelectedAsync(token).ConfigureAwait(false);
      return await RecognizeBpAsync(frame,context,token).ConfigureAwait(false);
    }
    public async Task<SmartBpEvidence> RecognizeBpAsync(OcrFrame frame, SmartBpOcrFieldParseContext? context=null,CancellationToken token=default)
    {
      var text=new Dictionary<SmartBpRecognitionRegion,OcrTextBlockResult>();var diagnostics=new List<string>();
      // Every region is from the original bundled 16:9 profile; never guess based on user's desktop.
      foreach(var region in Enum.GetValues<SmartBpRecognitionRegion>())
      {
        token.ThrowIfCancellationRequested();
        var r=Region(frame,region);
        var local=frame.Crop(r);
        string fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(local.Gray));
        if(regionCache.TryGetValue(region,out var cached)&&cached.W==local.Width&&cached.H==local.Height&&cached.Hash==fingerprint){text[region]=cached.Evidence;RegionCacheHits++;continue;}
        var result=await _engine.RecognizeAsync(local,11,false,token).ConfigureAwait(false);
        if(_engine is NativeTesseractOcr&&region is (SmartBpRecognitionRegion.LeftBottom or SmartBpRecognitionRegion.RightBottom))
        {
            int maxLabels=region==SmartBpRecognitionRegion.LeftBottom?4:1;
            var labels=BpFlatLabelSegments.FindRows(local,3,maxLabels,out bool invertRows);
            if(labels.Count>0)
            {
                var selected=new List<OcrTextLine>();
                var camp=region==SmartBpRecognitionRegion.LeftBottom?Camp.Sur:Camp.Hun;
                foreach(var item in labels)
                {
                    var crop=local.Crop(item.Area);if(invertRows)crop=crop.Invert();
                    var variants=new List<OcrTextLine>();
                    async Task ReadVariant(OcrFrame input,int scale,int psm)
                    {
                        var r=await _engine.RecognizeAsync(input,psm,false,token).ConfigureAwait(false);
                        if(r.Lines.Count!=1)return;
                        var l=r.Lines[0];int w=Math.Max(1,l.BoundingBox.Width/scale),h=Math.Max(1,l.BoundingBox.Height/scale);
                        variants.Add(l with{BoundingBox=new(item.Area.X+l.BoundingBox.X/scale,item.Area.Y+l.BoundingBox.Y/scale,w,h),
                           CenterX=item.Area.X+l.CenterX/scale,CenterY=item.Area.Y+l.CenterY/scale});
                    }
                    await ReadVariant(crop,1,7);
                    bool Exact(OcrTextLine l)=>_resolver.ResolveCharacterFromLine(l.Text,camp,-1,l.Provider).IsAutoApplySafe||SmartBpBusinessStateParser.IsUnselected(l.Text);
                    bool Strong()=>variants.Any(l=>l.Confidence>=.90&&(item.Row!=0||Exact(l)));
                    if(!Strong())await ReadVariant(crop.ScaleNearest(2),2,7);
                    if(!Strong())await ReadVariant(crop.Threshold(150).ScaleNearest(2),2,13);
                    var ordered=variants.OrderByDescending(l=>item.Row==0&&Exact(l)).ThenByDescending(l=>l.Confidence).ToArray();
                    if(ordered.Length==0)continue;
                    var best=ordered[0];
                    // Competing actual canonical labels in the same physical segment are ambiguous.
                    if(item.Row==0&&Exact(best)&&ordered.Skip(1).Any(l=>Exact(l)&&SmartBpOcrTextResolver.NormalizeForMatch(l.Text)!=SmartBpOcrTextResolver.NormalizeForMatch(best.Text)&&Math.Abs(best.Confidence-l.Confidence)<.08))continue;
                    selected.Add(best);
                }
                if(selected.Count>0){result=new(selected,string.Join("\n",selected.Select(l=>l.Text)),result.Provider);regionCache[region]=(local.Width,local.Height,fingerprint,result);text[region]=result;continue;}
            }
        }

        // Ban labels often appear in one merged OCR line; independently recognize each fixed visual column.
        int count=region==SmartBpRecognitionRegion.RightTop?4:region==SmartBpRecognitionRegion.LeftTop?2:0;
        if(count>0)
        {
          // When the original ROI is demonstrably a flat text-only surface, retain whole
          // geometric glyph runs instead of splitting names at arbitrary equal-column boundaries.
          var runs=BpFlatLabelSegments.Find(local,count,out bool invert);
          if(runs.Count>0){
              var complete=new List<OcrTextLine>();
              var camp=region==SmartBpRecognitionRegion.RightTop?Camp.Sur:Camp.Hun;
              foreach(var run in runs){
                 var crop=local.Crop(run);
                 if(invert)crop=crop.Invert();
                 async Task AddVariant(OcrFrame input,int scale,int psm)
                 {
                    var recognized=await _engine.RecognizeAsync(input,psm,false,token).ConfigureAwait(false);
                    // A segmented physical label must read as a single line; do not create a name
                    // from disconnected OCR pixels or merge separate text fragments.
                    if(recognized.Lines.Count!=1)return;
                    var line=recognized.Lines[0];
                    int x=run.X+line.BoundingBox.X/scale,y=run.Y+line.BoundingBox.Y/scale;
                    int w=Math.Max(1,line.BoundingBox.Width/scale),h=Math.Max(1,line.BoundingBox.Height/scale);
                    complete.Add(line with{BoundingBox=new(x,y,w,h),CenterX=run.X+line.CenterX/scale,CenterY=run.Y+line.CenterY/scale});
                 }
                 int start=complete.Count;
                 await AddVariant(crop,1,7);
                 bool Strong()=>complete.Skip(start).Any(l=>l.Confidence>=.90&&_resolver.ResolveCharacterFromLine(l.Text,camp,-1,l.Provider).IsAutoApplySafe);
                 if(!Strong())await AddVariant(crop.ScaleNearest(2),2,7);
                 if(!Strong())await AddVariant(crop.Threshold(150).ScaleNearest(2),2,13);
                 if(!Strong())await AddVariant(crop.ScaleNearest(3),3,8);
              }
              if(complete.Count>0){
                  result=new(complete,string.Join("\n",complete.Select(x=>x.Text)),result.Provider);
                  regionCache[region]=(local.Width,local.Height,fingerprint,result);text[region]=result;continue;
              }
          }

          var evidence=new List<OcrTextLine>(result.Lines.Where(l=>l.BoundingBox.Width<r.Width/count));
          // A long merged text line can still expose correct word-level native bounding boxes.
          if(result.Lines.Any(l=>l.BoundingBox.Width>=r.Width/count))
          {
              var words=await _engine.RecognizeAsync(local,11,true,token).ConfigureAwait(false);
              evidence.AddRange(words.Lines.Where(l=>l.BoundingBox.Width<r.Width/count));
          }
          for(int i=0;i<count;i++)
          {
            int x=local.Width*i/count,end=local.Width*(i+1)/count;
            var crop=local.Crop(new Rect(x,0,end-x,local.Height));
            var column=await _engine.RecognizeAsync(crop,11,false,token).ConfigureAwait(false);
            evidence.AddRange(column.Lines.Select(l=>l with {BoundingBox=l.BoundingBox with {X=l.BoundingBox.X+x},CenterX=l.CenterX+x}));
            // PSM 7 recovers a merged single character-name line when sparse-text mode fragments glyphs.
            if(column.Lines.Count>0&&(column.Lines.Count!=1||column.Lines[0].Confidence<.8))
            {
                var single=await _engine.RecognizeAsync(crop,7,false,token).ConfigureAwait(false);
                evidence.AddRange(single.Lines.Select(l=>l with {BoundingBox=l.BoundingBox with {X=l.BoundingBox.X+x},CenterX=l.CenterX+x}));
            }
          }
          result=new(evidence,string.Join("\n",evidence.Select(x=>x.Text)),result.Provider);
        }
        regionCache[region]=(local.Width,local.Height,fingerprint,result);text[region]=result;
      }
      var lifecycle=new SmartBpLifecycleStatusDetector().Detect(text[SmartBpRecognitionRegion.TopCenterStatus].Lines);
      diagnostics.AddRange(lifecycle.Diagnostics);
      var post=SmartBpPostBpStatusDetector.Detect(text[SmartBpRecognitionRegion.TopLeftStatus].Lines.Concat(text[SmartBpRecognitionRegion.TopCenterStatus].Lines).ToArray());
      diagnostics.Add($"post-bp: {post.Phase}; {post.Score:0.00}; {post.Reason}");
      var phaseRegion=Region(frame,SmartBpRecognitionRegion.PhaseTop);
      var phase=SmartBpOcrPhaseClassifier.Classify(text[SmartBpRecognitionRegion.PhaseTop].Lines,phaseRegion.Width,diagnostics).Phase;
      context??=new SmartBpOcrFieldParseContext{AuthoritativePhase=phase,IsGlobalSnapshot=true};
      var parsed=new Dictionary<SmartBpRecognitionRegion,SmartBpOcrParsedRegionResult>();
      foreach(var region in new[]{SmartBpRecognitionRegion.LeftTop,SmartBpRecognitionRegion.RightTop,SmartBpRecognitionRegion.LeftBottom,SmartBpRecognitionRegion.RightBottom})
      {
        var doc=_parser.ParseDetailed(region,text[region].Lines,context,Region(frame,region).Width);
        parsed.Add(region,doc);diagnostics.AddRange(doc.Diagnostics);
      }
      return new(phase,parsed,text,diagnostics);
    }
    public async Task<PostGameRecognition> RecognizePostGameAsync(ISelectedFrameSource source,CancellationToken token=default)
    {
      var frame=await source.CaptureSelectedAsync(token).ConfigureAwait(false);
      return await RecognizePostGameAsync(frame,token).ConfigureAwait(false);
    }
    public async Task<PostGameRecognition> RecognizePostGameAsync(OcrFrame frame,CancellationToken token=default)
    {
      // Upstream default 0-85% table ROI, fallback to full frame if fewer than two rows.
      var tableBounds=new Rect(0,0,frame.Width,Math.Max(1,(int)Math.Ceiling(frame.Height*.85)));
      var result=await ParseTable(frame.Crop(tableBounds),token).ConfigureAwait(false);
      if(result.Table.Rows.Count<2 && tableBounds.Height!=frame.Height)
      {
        var fallback=await ParseTable(frame,token).ConfigureAwait(false);
        if(fallback.Table.Rows.Count>=result.Table.Rows.Count)result=fallback;
      }
      return result;
    }
    private async Task<PostGameRecognition> ParseTable(OcrFrame frame,CancellationToken token)
    {
      // Name lines and individual word boxes are both actual OCR measurements. Use only name-bearing lines and numeric words.
      var lines=await _engine.RecognizeAsync(frame,11,false,token).ConfigureAwait(false);
      var words=await _engine.RecognizeAsync(frame,11,true,token).ConfigureAwait(false);
      var combined=lines.Lines.Where(x=>(x.Text.Contains('(')&&x.Text.Contains(')'))||(x.Text.Contains('（')&&x.Text.Contains('）')))
        .Concat(words.Lines.Where(x=>GameDataCellOcrCandidateSelector.TryNormalizeNumericText(x.Text,out _,out var exact)&&exact||x.Text.Trim() is "-" or "—" or "–")).ToArray();
      var parsed=GameDataTableOcrParser.Parse(combined);
      parsed=await RecoverMissingStats(frame,parsed,token).ConfigureAwait(false);
      // Missing values stay uncommitted; no fabricated zeros. The upstream OpenCV multi-variant grid recovery is a separate port.
      return new(parsed,combined,_engine.Provider);
    }
    // Original multi-variant cell recovery; only missing cells receive proven OCR candidates. A
    // shape-only digit-one is never independently accepted by the original candidate selector.
    async Task<GameDataTableParseResult> RecoverMissingStats(OcrFrame frame,GameDataTableParseResult parsed,CancellationToken token)
    {
        if(parsed.Layout is not {} layout||parsed.Rows.Count<2||layout.ColumnCenters.Count!=5||layout.EstimatedColumnWidth<12||layout.EstimatedRowHeight<12||parsed.MissingCells.Count==0)return parsed;
        var rows=parsed.Rows.ToDictionary(r=>r.RowIndex,r=>r.Values.ToArray());var diagnostics=parsed.Diagnostics.ToList();
        var remaining=new List<GameDataTableMissingCell>();
        foreach(var cell in parsed.MissingCells.Take(25)){
            token.ThrowIfCancellationRequested();
            int halfW=(int)Math.Round(layout.EstimatedColumnWidth*.38),halfH=(int)Math.Round(layout.EstimatedRowHeight*.36);
            int x=Math.Clamp((int)Math.Round(cell.ExpectedCenterX)-halfW,0,frame.Width-1),y=Math.Clamp((int)Math.Round(cell.ExpectedCenterY)-halfH,0,frame.Height-1);
            int right=Math.Clamp((int)Math.Round(cell.ExpectedCenterX)+halfW,x+1,frame.Width),bottom=Math.Clamp((int)Math.Round(cell.ExpectedCenterY)+halfH,y+1,frame.Height);
            var crop=frame.Crop(new(x,y,right-x,bottom-y));
            if(crop.Gray.Length>200000||crop.Width<5||crop.Height<7){remaining.Add(cell);continue;}
            var bright=crop.Gray.Average(v=>(double)v)<127?crop:crop.Invert();
            if(GameDataCellVisualAnalyzer.TryLocateText(bright,out var box,out var marker)&&!marker){
                int le=Math.Max(0,box.X-2),to=Math.Max(0,box.Y-2),ri=Math.Min(crop.Width,box.Right+2),bo=Math.Min(crop.Height,box.Bottom+2);
                crop=crop.Crop(new(le,to,ri-le,bo-to));bright=bright.Crop(new(le,to,ri-le,bo-to));
            }
            var candidates=new List<GameDataCellOcrCandidate>();
            async Task RecognizeVariant(string name,OcrFrame image){
                var result=await _engine.RecognizeAsync(image.ScaleNearest(2),7,false,token).ConfigureAwait(false);
                foreach(var line in result.Lines)candidates.Add(new(name,line.Text,line.Confidence,_engine.Provider));
            }
            await RecognizeVariant("original",crop);
            var selected=GameDataCellOcrCandidateSelector.Select(candidates);
            if(selected==null||selected.Confidence<PostGameOcrThresholds.FirstVariantEarlyAcceptConfidence){
               await RecognizeVariant("contrast",bright.Invert());
               await RecognizeVariant("binary",bright.Threshold(140).Invert());
               if(GameDataCellVisualAnalyzer.TryDetectDigitOne(bright,out var evidence)&&evidence!=null)candidates.Add(new("shape","1",evidence.Confidence,"OpenCV/shape"));
               selected=GameDataCellOcrCandidateSelector.Select(candidates);
            }
            if(selected!=null&&rows.TryGetValue(cell.RowIndex,out var values)&&cell.ColumnIndex>=0&&cell.ColumnIndex<values.Length&&string.IsNullOrWhiteSpace(values[cell.ColumnIndex])){
                values[cell.ColumnIndex]=selected.Value;diagnostics.Add($"Recovered row={cell.RowIndex} col={cell.ColumnIndex}: {selected.Value}; real OCR confidence={selected.Confidence:0.00}, variant votes={selected.SupportCount}");
            }else remaining.Add(cell);
        }
        return new(parsed.Rows.Select(r=>r with {Values=rows[r.RowIndex],HasAllDataColumns=rows[r.RowIndex].All(v=>!string.IsNullOrEmpty(v))}).ToArray(),diagnostics,remaining,layout);
    }}
