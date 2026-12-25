using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using Microsoft.Win32;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    public static string? InitialPackageFile;
    bool packageActivationHandled;
    void HandlePackageActivation(){
      if(NeoApplication.CaptureTest||packageActivationHandled||string.IsNullOrWhiteSpace(InitialPackageFile))return;
      packageActivationHandled=true;
      var path=InitialPackageFile;
      Confirm("导入前台布局包","导入选定的 .bpui 文件？原文件不会修改。",()=>_ = ImportActivatedPackage(path));
    }
    async Task ImportActivatedPackage(string path){
      try{if(!Path.GetExtension(path).Equals(".bpui",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))throw new InvalidDataException("找不到合法 .bpui 文件。");
        var root=Path.Combine(AppConstants.AppDataPath,"FrontedPackages",Guid.NewGuid().ToString("N"));
        var imported=await Task.Run(()=>FrontedPackage.Extract(path,root));
        packageDir.Value=imported.Root;PersistFrontPackage();InvalidateWebLayout();Go("front");Refresh();Report("已导入前台包。");
      }catch(Exception ex){Report("导入失败："+ex.Message);}
    }
    Node FileAssociationCard()=>Setting("BPUI 文件关联",Row(Btn("注册为可选打开方式",()=>Confirm("注册 BPUI 打开方式","将此独立 AwAUI 软件加入当前用户 .bpui 可选应用，不改变已设置的默认应用。",RegisterBpuiOpenWith)),Btn("Windows 默认应用",()=>_ = OpenDefaultApps())),"仅用户主动操作时注册，不影响原版文件关联。");
    async Task OpenDefaultApps(){if(OperatingSystem.IsWindows())await PlatformLaunchSettings();}
    async Task PlatformLaunchSettings()=>await Platform.Launcher.LaunchUriAsync(new Uri("ms-settings:defaultapps"));
    void RegisterBpuiOpenWith(){
      if(!OperatingSystem.IsWindows()||NeoApplication.CaptureTest)return;
      try{
        string executable=Environment.ProcessPath??throw new InvalidOperationException("无法确定当前应用路径。");
        if(!Path.GetFileName(executable).Equals("NeoBPSys.AwAUI.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("请从发布后的独立应用执行。");
        const string progId="NeoBPSys.AwAUI.Bpui";
        using(var type=Registry.CurrentUser.CreateSubKey(@"Software\Classes\"+progId)){type.SetValue("","Neo BP System AwAUI 布局包");using(var command=type.CreateSubKey(@"shell\open\command"))command.SetValue("",$"\"{executable}\" \"%1\"");}
        using(var choices=Registry.CurrentUser.CreateSubKey(@"Software\Classes\.bpui\OpenWithProgids"))choices.SetValue(progId,"",RegistryValueKind.String);
        settings.AssociateBpuiFiles=true;PersistSettings();Report("已注册可选打开方式；默认应用未更改。");
      }catch(Exception ex){Report("注册失败："+ex.Message);}
    }
}



