using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.Views.Windows;
using neo_bpsys_wpf.Helpers;
using WPFLocalizeExtension.Engine;
internal static partial class Program{
 [LibraryImport("user32.dll")] private static partial nint SetProcessDpiAwarenessContext(nint value);
 [LibraryImport("user32.dll")] private static partial nint SetThreadDpiAwarenessContext(nint value);
 [STAThread] static void Main(string[] args){if(args.Length!=3)throw new ArgumentException("image, profile, own output directory");SetProcessDpiAwarenessContext(-4);SetThreadDpiAwarenessContext(-4);CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo("zh-CN");LocalizeDictionary.Instance.Culture=CultureInfo.GetCultureInfo("zh-CN");
 var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary{Theme=Wpf.Ui.Appearance.ApplicationTheme.Dark});app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
 var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.UriSource=new Uri(Path.GetFullPath(args[0]));bitmap.EndInit();bitmap.Freeze();
 using var json=JsonDocument.Parse(File.ReadAllText(args[1]));var data=json.RootElement.GetProperty("Regions");
 var labels=new[]{("phase_top","SmartBpRegionPhaseTop"),("top_center_status","SmartBpRegionTopCenterStatus"),("top_left_status","SmartBpRegionTopLeftStatus"),("left_top","SmartBpRegionLeftTop"),("right_top","SmartBpRegionRightTop"),("left_bottom","SmartBpRegionLeftBottom"),("right_bottom","SmartBpRegionRightBottom")};
 var builder=RegionLayoutDefinition.Builder(I18nHelper.GetLocalizedString("SmartBpRegionEditor")!);foreach(var (id,label) in labels){var q=data.GetProperty(id);builder.AddNode(id,I18nHelper.GetLocalizedString(label)!,new(){Rect=new RelativeRect(q.GetProperty("X").GetDouble()*100,q.GetProperty("Y").GetDouble()*100,q.GetProperty("Width").GetDouble()*100,q.GetProperty("Height").GetDouble()*100),ClampToParent=false});}
 var win=new RegionEditorWindow(bitmap,builder.Build()){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-4000,Top=-2500};Directory.CreateDirectory(args[2]);win.Loaded+=(_,_)=>win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,()=>{try{win.Measure(new Size(win.Width,win.Height));win.Arrange(new Rect(0,0,win.Width,win.Height));win.UpdateLayout();var dpi=VisualTreeHelper.GetDpi(win);var rtb=new RenderTargetBitmap((int)Math.Ceiling(win.ActualWidth*2),(int)Math.Ceiling(win.ActualHeight*2),192,192,PixelFormats.Pbgra32);rtb.Render(win);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(rtb));using var f=File.Create(Path.Combine(args[2],"OriginalRegionEditor.png"));enc.Save(f);File.WriteAllText(Path.Combine(args[2],"dimensions.txt"),$"DIP {win.ActualWidth}x{win.ActualHeight}; visual DPI {dpi.PixelsPerInchX}x{dpi.PixelsPerInchY}; capture 192DPI; workarea {SystemParameters.WorkArea}; frame {bitmap.PixelWidth}x{bitmap.PixelHeight}");}catch(Exception ex){File.WriteAllText(Path.Combine(args[2],"ERROR.txt"),ex.ToString());}finally{win.Close();app.Shutdown();}});win.Show();app.Run();}
}
namespace neo_bpsys_wpf.Helpers{public static class I18nHelper{public static string? GetLocalizedString(string key)=>key switch{"Save"=>"保存","Cancel"=>"取消",_=>SmartBpLocalizationProvider.GetString(key,CultureInfo.CurrentUICulture)};}}
namespace neo_bpsys_wpf.Core{public interface IAppHost{public static IAppHost? Host=>null;IServiceProvider Services{get;}}}
namespace neo_bpsys_wpf.ProductTour{public interface ITutorialRunner{Task RunSequenceAsync(object owner,string key,CancellationToken token);}}
namespace neo_bpsys_wpf.Views.Windows{public partial class RegionEditorWindow{public const string TutorialPageKey="Window.SmartBp.RegionEditor";}}
