namespace NeoBPSys.AwAUI.Frontend;
// Original GPL geometry constants and normalizers, adapted from upstream 27d200c.
public static class FrontedDesignerGeometryHelper
{
 public const double CoordinateStep=.5D,DefaultSnapGridSize=10D,MinHitWidth=40D,MinHitHeight=24D,MinResizeWidth=1D,MinResizeHeight=1D;
 public static double Snap(double value)=>Math.Round(value/CoordinateStep,MidpointRounding.AwayFromZero)*CoordinateStep;
 public static double NormalizeCoordinate(double value,bool effectiveSnapEnabled=false,double snapGridSize=DefaultSnapGridSize)=>effectiveSnapEnabled?Math.Round(value/(snapGridSize>0?snapGridSize:DefaultSnapGridSize),MidpointRounding.AwayFromZero)*(snapGridSize>0?snapGridSize:DefaultSnapGridSize):Snap(value);
}
public readonly record struct FrontedDesignerResolvedBounds(double Left,double Top,double Width,double Height)
{
 public double Right=>Left+Width;public double Bottom=>Top+Height;
}
public static class FrontedDesignerBoundsResolver
{
 public static FrontedDesignerResolvedBounds Resolve(FrontedControl control,double? actualWidth=null,double? actualHeight=null)=>new(control.X,control.Y,Positive(control.Width)??Positive(actualWidth)??FrontedDesignerGeometryHelper.MinHitWidth,Positive(control.Height)??Positive(actualHeight)??FrontedDesignerGeometryHelper.MinHitHeight);
 static double? Positive(double? value)=>value is >0D&&double.IsFinite(value.Value)?value:null;
 public static FrontedDesignerResolvedBounds Union(IEnumerable<FrontedControl> controls){var list=controls.Select(c=>Resolve(c)).ToArray();if(list.Length==0)throw new InvalidOperationException("No selected controls");double left=list.Min(a=>a.Left),top=list.Min(a=>a.Top);return new(left,top,list.Max(a=>a.Right)-left,list.Max(a=>a.Bottom)-top);}
}
