// Original GPL-3.0 contact-sheet geometry adapted to owned grayscale buffers (no WPF/OpenCV).
namespace NeoBPSys.AwAUI.Ocr;
public sealed record SmartBpContactSheetRegion(SmartBpRecognitionRegion Region,Rect SheetRect,Rect OriginalRect);
public sealed record SmartBpContactSheet(OcrFrame Frame,IReadOnlyList<SmartBpContactSheetRegion> Regions);
public static class SmartBpOcrContactSheetBuilder
{
    const int Padding=24;
    public static SmartBpContactSheet Build(OcrFrame frame,SmartBpRecognitionLayoutProfile profile,IReadOnlyList<SmartBpRecognitionRegion> regions)
    {
      SmartBpRegionProfileCodec.Validate(profile);
      var rectangles=regions.Distinct().Select(region=>{
         var r=profile.Regions[SmartBpRegionProfileCodec.Id(region)];int x=Math.Clamp((int)Math.Floor(frame.Width*r.X),0,frame.Width-1),y=Math.Clamp((int)Math.Floor(frame.Height*r.Y),0,frame.Height-1);
         int right=Math.Clamp((int)Math.Ceiling(frame.Width*(r.X+r.Width)),x+1,frame.Width),bottom=Math.Clamp((int)Math.Ceiling(frame.Height*(r.Y+r.Height)),y+1,frame.Height);
         return (region,r:new Rect(x,y,right-x,bottom-y));
      }).ToArray();
      if(rectangles.Length==0)return new(new(1,1,[255]),[]);
      int width=rectangles.Max(x=>x.r.Width),height=rectangles.Sum(x=>x.r.Height)+Padding*(rectangles.Length-1);OcrFrame.ValidateSize(width,height);
      var pixels=new byte[checked(width*height)];Array.Fill(pixels,(byte)255);
      var mappings=new List<SmartBpContactSheetRegion>();int offset=0;
      foreach(var item in rectangles){
        var r=item.r;
        for(int y=0;y<r.Height;y++)frame.Gray.AsSpan((r.Y+y)*frame.Width+r.X,r.Width).CopyTo(pixels.AsSpan((offset+y)*width,r.Width));
        mappings.Add(new(item.region,new(0,offset,r.Width,r.Height),r));offset+=r.Height+Padding;
      }
      return new(new(width,height,pixels),mappings);
    }
}
public static class SmartBpOcrContactSheetMapper
{
    public static IReadOnlyDictionary<SmartBpRecognitionRegion,OcrTextBlockResult> MapLinesToRegions(OcrTextBlockResult result,IReadOnlyList<SmartBpContactSheetRegion> regions,out int unmapped)
    {
      var grouped=regions.ToDictionary(x=>x.Region,x=>new List<OcrTextLine>());unmapped=0;
      foreach(var line in result.Lines){
        var m=regions.FirstOrDefault(x=>line.CenterX>=x.SheetRect.Left&&line.CenterX<x.SheetRect.Right&&line.CenterY>=x.SheetRect.Top&&line.CenterY<x.SheetRect.Bottom);
        if(m==null){unmapped++;continue;}Rect rect=m.SheetRect,b=line.BoundingBox;
        int x=Math.Max(rect.X,b.X),y=Math.Max(rect.Y,b.Y),right=Math.Min(rect.Right,b.Right),bottom=Math.Min(rect.Bottom,b.Bottom);
        if(right<=x||bottom<=y){unmapped++;continue;}
        grouped[m.Region].Add(line with {BoundingBox=new(x-rect.X,y-rect.Y,right-x,bottom-y),CenterX=line.CenterX-rect.X,CenterY=line.CenterY-rect.Y});
      }
      return grouped.ToDictionary(x=>x.Key,x=>{var lines=x.Value.OrderBy(l=>l.CenterY).ThenBy(l=>l.CenterX).ToArray();return new OcrTextBlockResult(lines,string.Join("\n",lines.Select(l=>l.Text)),result.Provider);});
    }
}
