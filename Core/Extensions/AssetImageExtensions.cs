using neo_bpsys_wpf.Core.Helpers;
namespace neo_bpsys_wpf.Core.Extensions;
public static class AssetImageExtensions
{
    public static AssetImage ToGrayKeepAlpha(this AssetImage source) => source with { Grayscale = true };
    public static AssetImage Overlay(this AssetImage source, AssetImage overlay) => source with { OverlayPath = overlay.FilePath };
}
