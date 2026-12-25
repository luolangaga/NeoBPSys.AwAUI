using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Services;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 async Task ImportLegacyFrontedPackage()
 {
  try{
   if(NeoApplication.CaptureTest)return;
   var config=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择旧版 v2 Config.json",AllowMultiple=false});
   if(!config.IsOk||config.Value?.FirstOrDefault()?.Path is not {} configPath)return;
   var layouts=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择旧版各布局 Config-*.json（可多选；取消则使用默认布局）",AllowMultiple=true});
   string[] paths=layouts.IsOk?layouts.Value?.Where(f=>f.Path is not null).Select(f=>f.Path!).ToArray()??[]:[];
   var images=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择旧版布局引用图片（可多选；取消则保留默认素材）",AllowMultiple=true});
   string[] resources=images.IsOk?images.Value?.Where(f=>f.Path is not null).Select(f=>f.Path!).ToArray()??[]:[];
   var dispatcher=Root?.Host?.Dispatcher;
   var migrated=await Task.Run(async()=>{
    var converter=new PortableLegacyFrontedConverter(Path.Combine(ResourceRoot,"FrontedLayouts"));
    var result=await new PortableLegacyV2MigrationService().MigrateAsync(configPath,paths,Path.Combine(AppConstants.AppDataPath,"Migrations"),converter.ConvertAsync,selectedResourcePaths:resources);
    if(!result.Success||!result.FrontedConverted)throw new InvalidDataException("旧版布局未成功转换");
    var archive=Path.Combine(result.OutputDirectory,"FrontedLayouts","converted.bpui");
    string target=Path.Combine(AppConstants.AppDataPath,"FrontedPackages",Guid.NewGuid().ToString("N"),"layout");
    var package=FrontedPackage.Extract(archive,target);return (package.Root,result.ConfigPath,result.OutputDirectory);
   });
   dispatcher?.Post(()=>{
    packageDir.Value=migrated.Root;PersistFrontPackage();InvalidateWebLayout();Refresh();
    var diagnosticPath=Path.Combine(migrated.OutputDirectory,"FrontedLayouts","conversion-diagnostics.json");
    if(File.Exists(diagnosticPath)){using var document=System.Text.Json.JsonDocument.Parse(File.ReadAllText(diagnosticPath));var entries=document.RootElement.EnumerateArray().Select(d=>new ValidationDetailsItem("提示","LEGACY_CONVERSION","","",d.ValueKind==System.Text.Json.JsonValueKind.String?d.GetString()??"":d.GetRawText())).ToArray();if(entries.Length>0)OpenValidationDetails(entries);}
    Report("旧版布局已转换并激活；原配置未修改，新配置副本在 "+migrated.ConfigPath+"。下次打开前台窗口生效。");
   });
  }catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report("旧版布局迁移失败："+ex.Message));}
 }
}


