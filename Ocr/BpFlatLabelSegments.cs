namespace NeoBPSys.AwAUI.Ocr;

/// <summary>Conservative text-only ROI segmentation. Only acts on almost uniform high-contrast
/// single-row surfaces. Never interprets shapes as names; native OCR reads every segment.</summary>
internal static class BpFlatLabelSegments
{
    public static IReadOnlyList<Rect> Find(OcrFrame frame,int maxLabels,out bool invert)
    {
        invert=false;
        if(frame.Width<40||frame.Height<20||maxLabels<1||frame.Gray.Length>2_000_000)return [];
        var histogram=new int[256];
        foreach(byte value in frame.Gray)histogram[value]++;
        int background=Array.IndexOf(histogram,histogram.Max());
        int flat=0;for(int v=Math.Max(0,background-12);v<=Math.Min(255,background+12);v++)flat+=histogram[v];
        if(flat<frame.Gray.Length*.84||background>55&&background<200)return [];
        invert=background<128;
        bool brightInk=invert;int threshold=brightInk?Math.Min(205,background+90):Math.Max(50,background-90);
        var rows=new int[frame.Height];var cols=new int[frame.Width];int pixels=0;
        for(int y=0;y<frame.Height;y++)for(int x=0;x<frame.Width;x++){
            byte value=frame.Gray[y*frame.Width+x];if(brightInk?value>=threshold:value<=threshold){rows[y]++;pixels++;}
        }
        if(pixels<24||pixels>frame.Gray.Length*.18)return [];
        int y0=Array.FindIndex(rows,v=>v>=2),y1=Array.FindLastIndex(rows,v=>v>=2);
        if(y0<0||y1-y0<7||y1-y0>frame.Height*.63)return [];
        // Avoid a multi-row read: a meaningful gap separates two lines.
        int gap=0;for(int y=y0;y<=y1;y++){if(rows[y]>=2)gap=0;else if(++gap>Math.Max(4,(y1-y0)/4))return [];}
        for(int y=y0;y<=y1;y++)for(int x=0;x<frame.Width;x++){
            byte value=frame.Gray[y*frame.Width+x];if(brightInk?value>=threshold:value<=threshold)cols[x]++;
        }
        int joinGap=Math.Max(4,(y1-y0)/2);var spans=new List<(int Start,int End)>();
        int first=-1,last=-1;
        for(int x=0;x<frame.Width;x++)if(cols[x]>=2){
            if(first<0){first=last=x;continue;}
            if(x-last>joinGap){spans.Add((first,last));first=x;}
            last=x;
        }
        if(first>=0)spans.Add((first,last));
        if(spans.Count==0||spans.Count>maxLabels)return [];
        var result=new List<Rect>();int padding=Math.Clamp((y1-y0)/3,4,18);
        foreach(var span in spans){
           if(span.End-span.Start<5||span.End-span.Start>frame.Width*.45)return [];
           int l=Math.Max(0,span.Start-padding),t=Math.Max(0,y0-padding),r=Math.Min(frame.Width,span.End+padding+1),b=Math.Min(frame.Height,y1+padding+1);
           result.Add(new(l,t,r-l,b-t));
        }
        return result;
    }
    public static IReadOnlyList<(Rect Area,int Row)> FindRows(OcrFrame frame,int maxRows,int maxLabels,out bool invert)
    {
        invert=false;if(frame.Width<40||frame.Height<20||frame.Gray.Length>2_000_000)return [];
        var histogram=new int[256];foreach(byte v in frame.Gray)histogram[v]++;
        int background=Array.IndexOf(histogram,histogram.Max());
        int flat=0;for(int v=Math.Max(0,background-12);v<=Math.Min(255,background+12);v++)flat+=histogram[v];
        if(flat<frame.Gray.Length*.84||background>55&&background<200)return [];
        invert=background<128;bool brightInk=invert;
        int threshold=brightInk?Math.Min(205,background+90):Math.Max(50,background-90);
        var vertical=new int[frame.Height];for(int y=0;y<frame.Height;y++)for(int x=0;x<frame.Width;x++){
          byte value=frame.Gray[y*frame.Width+x];if(brightInk?value>=threshold:value<=threshold)vertical[y]++;
        }
        if(vertical.Sum()<24||vertical.Sum()>frame.Gray.Length*.18)return [];
        var bands=new List<(int First,int Last)>();int first=-1,last=-1;
        for(int y=0;y<vertical.Length;y++)if(vertical[y]>=2){if(first<0){first=last=y;continue;}if(y-last>Math.Max(5,frame.Height/55)){bands.Add((first,last));first=y;}last=y;}
        if(first>=0)bands.Add((first,last));if(bands.Count==0||bands.Count>maxRows)return [];
        var all=new List<(Rect Area,int Row)>();
        for(int row=0;row<bands.Count;row++){
           var band=bands[row];int h=band.Last-band.First+1;if(h<8||h>frame.Height*.55)return [];
           var cols=new int[frame.Width];for(int y=band.First;y<=band.Last;y++)for(int x=0;x<frame.Width;x++){
             byte v=frame.Gray[y*frame.Width+x];if(brightInk?v>=threshold:v<=threshold)cols[x]++;
           }
           var spans=new List<(int Start,int End)>();first=-1;last=-1;
           for(int x=0;x<cols.Length;x++)if(cols[x]>=2){
               if(first<0){first=last=x;continue;}if(x-last>Math.Max(4,h/2)){spans.Add((first,last));first=x;}last=x;
           }
           if(first>=0)spans.Add((first,last));if(spans.Count==0||spans.Count>maxLabels)return [];
           int padding=Math.Clamp(h/3,4,18);
           int top=Math.Max(0,band.First-padding),bottom=Math.Min(frame.Height,band.Last+padding+1);
           if(row>0)top=Math.Max(top,(bands[row-1].Last+band.First)/2+1);
           if(row+1<bands.Count)bottom=Math.Min(bottom,(band.Last+bands[row+1].First)/2+1);
           foreach(var span in spans){
             if(span.End-span.Start<5||span.End-span.Start>frame.Width*.45)return [];
             int l=Math.Max(0,span.Start-padding),r=Math.Min(frame.Width,span.End+padding+1);
             all.Add((new(l,top,r-l,bottom-top),row));
           }
        }
        return all;
    }

}
