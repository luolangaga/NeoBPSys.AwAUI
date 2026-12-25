namespace neo_bpsys_wpf.Core.Services;
public enum ProductTourPlacement {Auto,Left,Right,Top,Bottom,LeftTop,LeftBottom,RightTop,RightBottom,TopLeft,TopRight,BottomLeft,BottomRight,Center}
public enum ProductTourAvatarPlacement {Auto,TopLeft,TopRight,BottomRight}
public enum TutorialAvatarPose {Idle,LeftTop,LeftBottom,RightTop,RightBottom}
public readonly record struct TourLayoutSize(double Width,double Height);
public readonly record struct TourLayoutPoint(double X,double Y)
{
    public static TourLayoutVector operator -(TourLayoutPoint a,TourLayoutPoint b)=>new(a.X-b.X,a.Y-b.Y);
}
public readonly record struct TourLayoutVector(double X,double Y){public double Length=>Math.Sqrt(X*X+Y*Y);}
public readonly record struct TourLayoutRect(double X,double Y,double Width,double Height)
{
    public static TourLayoutRect Empty=>new(double.PositiveInfinity,double.PositiveInfinity,double.NegativeInfinity,double.NegativeInfinity);
    bool IsEmpty=>Width<0;
    public double Left=>X;public double Top=>Y;
    public double Right=>IsEmpty?double.NegativeInfinity:X+Width;
    public double Bottom=>IsEmpty?double.NegativeInfinity:Y+Height;
    public TourLayoutSize Size=>new(Width,Height);
    public bool Contains(TourLayoutRect other)=>!IsEmpty&&!other.IsEmpty&&other.Left>=Left&&other.Right<=Right&&other.Top>=Top&&other.Bottom<=Bottom;
    public static TourLayoutRect Inflate(TourLayoutRect rect,TourLayoutSize size)=>rect.IsEmpty?rect:new(rect.X-size.Width,rect.Y-size.Height,rect.Width+size.Width*2,rect.Height+size.Height*2);
}
