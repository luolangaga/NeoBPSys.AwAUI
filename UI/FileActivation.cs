using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Services;
using Microsoft.Win32;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    public static string? InitialPackageFile;
    bool packageActivationHandled; PortableBpuiActivationRelay? bpuiRelay; readonly Queue<string> pendingBpuiActivations=new();
    public static string BpuiInstanceIdentity=>Environment.ProcessPath??AppContext.BaseDirectory;
    void HandlePackageActivation(){
      if(NeoApplication.CaptureTest||packageActivationHandled)return;
      packageActivationHandled=true;
      bpuiRelay=new PortableBpuiActivationRelay(BpuiInstanceIdentity);
      bpuiRelay.Start(path=>Root?.Host?.Dispatcher?.Post(()=>ConfirmBpuiActivation(path)));
      if(!string.IsNullOrWhiteSpace(InitialPackageFile))ConfirmBpuiActivation(InitialPackageFile);
    }
    void ConfirmBpuiActivation(string path){
      if(modalOpen.Value||primaryExitDialogOpen.Value||primaryExitConfirmed||bpuiImportBusy){if(pendingBpuiActivations.Count<16)pendingBpuiActivations.Enqueue(path);return;}
      Confirm("导入前台布局包","从选定路径导入 .bpui？原文件不会修改："+Path.GetFileName(path),()=>_ = ImportActivatedPackage(path));
    }
    bool bpuiImportBusy;
    void ProcessPendingBpuiActivation(){if(modalOpen.Value||primaryExitDialogOpen.Value||primaryExitConfirmed||bpuiImportBusy||pendingBpuiActivations.Count==0)return;ConfirmBpuiActivation(pendingBpuiActivations.Dequeue());}
    void DisposeBpuiActivation(){pendingBpuiActivations.Clear();if(bpuiRelay is {} relay){bpuiRelay=null;_ = relay.DisposeAsync();}}
    async Task ImportActivatedPackage(string path){bpuiImportBusy=true;
      try{if(!Path.GetExtension(path).Equals(".bpui",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))throw new InvalidDataException("找不到合法 .bpui 文件。");
        var root=Path.Combine(AppConstants.AppDataPath,"FrontedPackages",Guid.NewGuid().ToString("N"));
        var imported=await ExtractBpuiPackageAsync(path,root);
        packageDir.Value=imported.Root;PersistFrontPackage();InvalidateWebLayout();Go("front");Refresh();Report("已导入前台包。");
      }catch(Exception ex){Report("导入失败："+ex.Message);}finally{bpuiImportBusy=false;ProcessPendingBpuiActivation();}
    }
    static async Task<FrontedPackage> ExtractBpuiPackageAsync(string source,string target){
      string normalized=target+".normalized.zip";
      Directory.CreateDirectory(Path.GetDirectoryName(target)!);
      try{
        var service=new neo_bpsys_wpf.Core.Services.Archives.SevenZipArchiveService();
        await service.NormalizeToZipAsync(source,normalized,progress:null,CancellationToken.None);
        return await Task.Run(()=>FrontedPackage.Extract(normalized,target));
      }finally{try{if(File.Exists(normalized))File.Delete(normalized);}catch(IOException){}}
    }
    static async Task CopyBpuiArchiveBoundedAsync(Stream source,Stream destination){
      const long max=512L*1024*1024;
      byte[] buffer=new byte[81920];long total=0;int count;
      while((count=await source.ReadAsync(buffer))>0){total+=count;if(total>max)throw new InvalidDataException("BPUI archive exceeds the 512 MiB safety limit.");await destination.WriteAsync(buffer.AsMemory(0,count));}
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




