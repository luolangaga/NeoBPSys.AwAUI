// GPL-3.0 adaptation of upstream RegionEditorWindow selection geometry (27d200c).
namespace NeoBPSys.AwAUI.Ocr;
public enum SmartBpRegionDragHandle{Move,TopLeft,Top,TopRight,Left,Right,BottomLeft,Bottom,BottomRight}
/// <summary>Transactional draft for the seven real SmartBP root nodes. All edits are clone-local
/// until the native owner window saves. Positions are normalized to the source image, not viewport/DPI.</summary>
public sealed class SmartBpRegionEditorDraft
{
    public static IReadOnlyList<SmartBpRecognitionRegion> OrderedRegions {get;}=Array.AsReadOnly(new[]{SmartBpRecognitionRegion.PhaseTop,SmartBpRecognitionRegion.TopCenterStatus,SmartBpRecognitionRegion.TopLeftStatus,SmartBpRecognitionRegion.LeftTop,SmartBpRecognitionRegion.RightTop,SmartBpRecognitionRegion.LeftBottom,SmartBpRecognitionRegion.RightBottom});
    // Keep the established AOT OCR profile codec's minimum viable crop; upstream WPF itself permits 1 pixel.
    const double Minimum=.005;
    SmartBpRecognitionLayoutProfile profile;
    public SmartBpRecognitionRegion Selected{get;private set;}=SmartBpRecognitionRegion.PhaseTop;
    public SmartBpRegionEditorDraft(SmartBpRecognitionLayoutProfile original)=>profile=SmartBpRegionProfileCodec.Clone(original);
    public SmartBpRecognitionRegionRect Rect(SmartBpRecognitionRegion region){var p=profile.Regions[SmartBpRegionProfileCodec.Id(region)];return new(){X=p.X,Y=p.Y,Width=p.Width,Height=p.Height};}
    public void Select(SmartBpRecognitionRegion id){if(!OrderedRegions.Contains(id))throw new ArgumentOutOfRangeException(nameof(id));Selected=id;}
    public void Replace(SmartBpRecognitionLayoutProfile imported){profile=SmartBpRegionProfileCodec.Clone(imported);}
    public SmartBpRecognitionLayoutProfile Snapshot()=>SmartBpRegionProfileCodec.Clone(profile);
    public void Commit(SmartBpRecognitionRegion id,SmartBpRecognitionRegionRect region,int frameWidth,int frameHeight){
       if(frameWidth<=0||frameHeight<=0)throw new ArgumentOutOfRangeException(nameof(frameWidth));
       var normalized=SmartBpRegionProfileCodec.Edit(Rect(id),region.X,region.Y,region.Width,region.Height);
       profile.Regions[SmartBpRegionProfileCodec.Id(id)]=normalized;profile.Id="user-custom";profile.BaseAspectRatio=$"{frameWidth}:{frameHeight}";Select(id);
    }
    public static SmartBpRecognitionRegionRect Drag(SmartBpRecognitionRegionRect original,SmartBpRegionDragHandle handle,double dx,double dy,int width,int height)
    {
       if(width<=0||height<=0||!double.IsFinite(dx+dy))throw new ArgumentOutOfRangeException(nameof(width));
       // The normalized deltas are derived from the scaled frame: clamp one edge at a time to preserve the opposite edge.
       if(handle==SmartBpRegionDragHandle.Move)return SmartBpRegionProfileCodec.Edit(original,original.X+dx,original.Y+dy,original.Width,original.Height);
       double l=original.X,t=original.Y,r=l+original.Width,b=t+original.Height;
       double minW=Math.Max(Minimum,1d/width),minH=Math.Max(Minimum,1d/height);
       static double Clamp(double v,double min,double max)=>Math.Clamp(v,min,Math.Max(min,max));
       if(handle is SmartBpRegionDragHandle.TopLeft or SmartBpRegionDragHandle.Left or SmartBpRegionDragHandle.BottomLeft)l=Clamp(l+dx,0,r-minW);
       if(handle is SmartBpRegionDragHandle.TopRight or SmartBpRegionDragHandle.Right or SmartBpRegionDragHandle.BottomRight)r=Clamp(r+dx,l+minW,1);
       if(handle is SmartBpRegionDragHandle.TopLeft or SmartBpRegionDragHandle.Top or SmartBpRegionDragHandle.TopRight)t=Clamp(t+dy,0,b-minH);
       if(handle is SmartBpRegionDragHandle.BottomLeft or SmartBpRegionDragHandle.Bottom or SmartBpRegionDragHandle.BottomRight)b=Clamp(b+dy,t+minH,1);
       return new(){X=l,Y=t,Width=r-l,Height=b-t};
    }
    public OcrFrame CropSelected(OcrFrame frame)
    {
       var region=Rect(Selected);int x=Math.Clamp((int)Math.Round(region.X*frame.Width),0,frame.Width-1),y=Math.Clamp((int)Math.Round(region.Y*frame.Height),0,frame.Height-1);
       int w=Math.Clamp((int)Math.Round(region.Width*frame.Width),1,frame.Width-x),h=Math.Clamp((int)Math.Round(region.Height*frame.Height),1,frame.Height-y);
       return frame.Crop(new Rect(x,y,w,h));
    }
    public static (double WindowWidth,double WindowHeight,double Scale) CalculateWindow(int sourceWidth,int sourceHeight,double workWidth,double workHeight)
    {
       if(sourceWidth<=0||sourceHeight<=0||workWidth<=0||workHeight<=0)throw new ArgumentOutOfRangeException(nameof(sourceWidth));
       // Exact upstream ConfigureWindowScaleToScreen constants and no upscaling.
       var scale=Math.Min(1,Math.Min(Math.Max(320,workWidth-360-64)/sourceWidth,Math.Max(240,workHeight-96)/sourceHeight));
       return(Math.Min(workWidth,Math.Max(980,360+sourceWidth*scale+64)),Math.Min(workHeight,Math.Max(720,sourceHeight*scale+96)),scale);
    }
    public static void SaveAtomic(string path,SmartBpRecognitionLayoutProfile result){
       SmartBpRegionProfileCodec.Validate(result);var full=Path.GetFullPath(path);Directory.CreateDirectory(Path.GetDirectoryName(full)!);
       var temporary=full+"."+Guid.NewGuid().ToString("N")+".tmp";
       try{SmartBpRegionProfileCodec.SaveNew(temporary,result);File.Move(temporary,full,true);}
       finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
