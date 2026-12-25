namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    internal static string OriginalBrandIconPath=>Path.Combine(AssetRoot,"icon.png");
    internal static string BrandIconPath{
        get{var path=Path.Combine(AppContext.BaseDirectory,"Brand","NeoBP.png");return File.Exists(path)?path:OriginalBrandIconPath;}
    }
}