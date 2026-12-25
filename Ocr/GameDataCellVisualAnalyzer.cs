// GPL-3.0 adaptation of upstream GameDataCellVisualAnalyzer: replace OpenCV operations with
// grayscale threshold, 8-connected components, and 2x3 morphological closing.
namespace NeoBPSys.AwAUI.Ocr;
public sealed record GameDataDigitOneVisualEvidence(Rect BoundingBox,double AspectRatio,double FillRatio,double Threshold,double Confidence);
public static class GameDataCellVisualAnalyzer
{
  static (double Mean,double Deviation) Stats(OcrFrame f){double sum=0,sq=0;foreach(byte b in f.Gray){sum+=b;sq+=(double)b*b;}double mean=sum/f.Gray.Length;return(mean,Math.Sqrt(Math.Max(0,sq/f.Gray.Length-mean*mean)));}
  static byte[] Mask(OcrFrame f,double threshold){var m=new byte[f.Gray.Length];for(int i=0;i<m.Length;i++)m[i]=(byte)(f.Gray[i]>threshold?1:0);return m;}
  static byte[] Morph(byte[] src,int w,int h,bool dilate)
  {
    var dst=new byte[src.Length];for(int y=0;y<h;y++)for(int x=0;x<w;x++){
      int value=dilate?0:1;
      for(int dy=-1;dy<=1;dy++)for(int dx=0;dx<=1;dx++){
         int sx=x+dx,sy=y+dy;int v=sx>=0&&sx<w&&sy>=0&&sy<h?src[sy*w+sx]:(dilate?0:1);value=dilate?Math.Max(value,v):Math.Min(value,v);
      }dst[y*w+x]=(byte)value;}return dst;
  }
  static IReadOnlyList<(Rect Bounds,int Area)> Components(byte[] mask,int w,int h)
  {
    var src=(byte[])mask.Clone();var queue=new int[src.Length];var boxes=new List<(Rect,int)>();
    for(int i=0;i<src.Length;i++){if(src[i]==0)continue;int head=0,tail=0;queue[tail++]=i;src[i]=0;int minX=i%w,maxX=minX,minY=i/w,maxY=minY;
      while(head<tail){int p=queue[head++],x=p%w,y=p/w;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
        for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){int nx=x+dx,ny=y+dy;if(nx<0||ny<0||nx>=w||ny>=h)continue;int n=ny*w+nx;if(src[n]!=0){src[n]=0;queue[tail++]=n;}}}
      boxes.Add((new(minX,minY,maxX-minX+1,maxY-minY+1),tail));
    }return boxes;
  }
  public static bool TryLocateText(OcrFrame cell,out Rect bounds,out bool emptyMarker)
  {
    bounds=default;emptyMarker=false;if(cell.Gray.Length>1_000_000)return false;
    var stats=Stats(cell);double threshold=Math.Clamp(stats.Mean+Math.Max(24,stats.Deviation),110,210);
    var boxes=Components(Mask(cell,threshold),cell.Width,cell.Height).Select(p=>p.Bounds)
      .Where(b=>b.X>0&&b.Y>0&&b.Right<cell.Width&&b.Bottom<cell.Height&&b.Width<cell.Width*.85&&b.Height>=1&&b.Width>=2&&b.Width*b.Height>=3&&Math.Abs(b.Y+b.Height/2d-cell.Height/2d)<cell.Height*.32).ToArray();
    if(boxes.Length==0)return false;int left=boxes.Min(b=>b.Left),top=boxes.Min(b=>b.Top);bounds=new(left,top,boxes.Max(b=>b.Right)-left,boxes.Max(b=>b.Bottom)-top);
    if(Math.Abs(bounds.X+bounds.Width/2d-cell.Width/2d)>cell.Width*.25)return false;
    emptyMarker=boxes.Length==1&&bounds.Width>=bounds.Height*3&&bounds.Height<=cell.Height*.15&&bounds.Width<=cell.Width*.4;
    return emptyMarker||bounds.Height>=cell.Height*.28;
  }
  public static bool TryDetectDigitOne(OcrFrame cell,out GameDataDigitOneVisualEvidence? evidence)
  {
    evidence=null;if(cell.Width<12||cell.Height<16||cell.Gray.Length>1_000_000)return false;
    var stats=Stats(cell);double threshold=Math.Clamp(stats.Mean+Math.Max(24,stats.Deviation*1.05),110,210);var mask=Mask(cell,threshold);
    int ignored=Math.Min(4,cell.Height/5);Array.Clear(mask,(cell.Height-ignored)*cell.Width,ignored*cell.Width);
    var closed=Morph(Morph(mask,cell.Width,cell.Height,true),cell.Width,cell.Height,false);
    double cx=cell.Width/2d,cy=(cell.Height-ignored)/2d;
    foreach(var (box,area) in Components(closed,cell.Width,cell.Height)){
       if(box.Width<2||box.Height<cell.Height*.45||box.Height>cell.Height-ignored)continue;
       double aspect=box.Height/(double)box.Width,bcx=box.X+box.Width/2d,bcy=box.Y+box.Height/2d;
       if(aspect<1.35||box.Width>cell.Width*.25||Math.Abs(bcx-cx)>cell.Width*.18||Math.Abs(bcy-cy)>cell.Height*.24)continue;
       double fill=area/(double)(box.Width*box.Height);if(fill is <.10 or >.88)continue;
       double score=.45*Math.Clamp(box.Height/(cell.Height*.72),0,1)+.35*Math.Clamp(aspect/2.2,0,1)+.20*(1-Math.Clamp(Math.Abs(bcx-cx)/(cell.Width*.18),0,1));
       var candidate=new GameDataDigitOneVisualEvidence(box,aspect,fill,threshold,Math.Clamp(score,0,.82));if(evidence==null||candidate.Confidence>evidence.Confidence)evidence=candidate;
    }return evidence!=null;
  }
}
