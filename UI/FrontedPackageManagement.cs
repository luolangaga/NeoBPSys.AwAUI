using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;
using neo_bpsys_wpf.Core;
using System.Text.Json;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 string InstalledPackageStore=>Path.Combine(AppConstants.AppDataPath,"FrontedPackages");
 sealed record InstalledPack(string Path,string Name,string Id,int WindowCount);
 IReadOnlyList<InstalledPack> InstalledPackages(){
  if(NeoApplication.CaptureTest||!Directory.Exists(InstalledPackageStore))return [];
  var result=new List<InstalledPack>();
  foreach(var dir in Directory.EnumerateDirectories(InstalledPackageStore).Take(256)){
   if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
   var layout=Path.Combine(dir,"layout");var manifest=Path.Combine(layout,"manifest.json");
   if(!File.Exists(manifest)||(File.GetAttributes(layout)&FileAttributes.ReparsePoint)!=0||new FileInfo(manifest).Length>1024*1024)continue;
   try{using var data=JsonDocument.Parse(File.ReadAllText(manifest));var json=data.RootElement;var id=json.Str("PackageId");if(json.Str("Format")!="neo-bpsys-bpui"||id is null)continue;
    result.Add(new(layout,json.Str("Name")??id,id,json.Get("Content").Items("Layouts").Count()+json.Get("Content").Items("CustomWindows").Count()));}catch(Exception){}
  }return result.OrderBy(p=>p.Name,StringComparer.CurrentCulture).ToArray();
 }
 void ActivateInstalledPackage(string path){if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  try{
   if(!string.IsNullOrEmpty(path))_=FrontedPackage.LoadDirectory(path);
   string previous=packageDir.Value;if(string.Equals(previous,path,StringComparison.OrdinalIgnoreCase)){Refresh();return;}
   packageDir.Value=path;try{PersistFrontPackage();}catch{packageDir.Value=previous;throw;}
   InvalidateWebLayout();
   // Original registry retains existing built-ins; custom IDs are scoped to the old package.
   foreach(var key in frontWindows.Keys.ToArray()){if(WindowTypes.Any(item=>item.Key==key))RefreshSavedFrontLayout(key);else DestroyFront(key);}
   Refresh();Report(path.Length==0?"已恢复系统默认布局":"已切换前台布局包");
  }catch(Exception e){Report(e.Message);}
 }
 FrontedPackageWorkspace EnsureEditablePackage(){
  if(!string.IsNullOrWhiteSpace(packageDir.Value))return new(packageDir.Value);
  var created=FrontedPackageWorkspace.CreateDefault(InstalledPackageStore,ResourceRoot,"本地自定义布局");
  ActivateInstalledPackage(created.Root);return created;
 }
 async Task DuplicateInstalledPackage(string path,string newName){if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  try{var pkg=FrontedPackage.LoadDirectory(path);var layouts=new Dictionary<string,string>();var behaviors=new Dictionary<string,string>();foreach(var window in pkg.Windows){if(ReadOverride(window.Window,pkg.PackageId) is {} l)layouts[window.Window]=l;if(EditedBehaviorPath(window.Window,pkg) is {} b)behaviors[window.Window]=b;}var copied=await Task.Run(()=>new FrontedPackageWorkspace(path).Duplicate(InstalledPackageStore,newName,layouts,behaviors));Root?.Host?.Dispatcher?.Post(()=>{ActivateInstalledPackage(copied.Root);Report("已复制布局包");});}catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report(ex.Message));}
 }
 void ArchiveInstalledPackage(string path)
 {if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  try{
   string store=Path.GetFullPath(InstalledPackageStore).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
   string parent=Path.GetDirectoryName(Path.GetFullPath(path))??throw new InvalidDataException("Invalid package path");
   if(!parent.StartsWith(store,StringComparison.OrdinalIgnoreCase)||Path.GetFileName(path)!="layout"||(File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid archive target");
   if(packageDir.Value==path)ActivateInstalledPackage("");
   string archive=Path.Combine(AppConstants.AppDataPath,"FrontedPackagesArchive");Directory.CreateDirectory(archive);
   Directory.Move(parent,Path.Combine(archive,Path.GetFileName(parent)+"-"+Guid.NewGuid().ToString("N")[..8]));Refresh();Report("已移至布局包归档，可恢复");
  }catch(Exception e){Report(e.Message);}
 }
 void RenameInstalledPackage(string path,string oldName){if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  string draft=oldName;ShowModal(()=>Box("column",Tx("重命名布局包","heading"),TourTarget(Field(draft,s=>draft=s),"RenamePackageField"),Row(Btn("取消",CloseModal),TourTarget(Btn("保存",()=>{try{new FrontedPackageWorkspace(path).Rename(draft);CloseModal();Refresh();}catch(Exception e){Report(e.Message);}},"btn btn-primary"),"RenamePackageAcceptButton"))));
 }
 Node InstalledFrontedPackagesCard(){
  var list=InstalledPackages();
  return Card("布局包",
   Row(Btn("内置默认",()=>ActivateInstalledPackage(""),string.IsNullOrEmpty(packageDir.Value)?"btn btn-primary":"btn"),Btn("导入 .bpui",()=>_ = ImportFrontPackage()),Btn("导入旧版 v2",()=>_ = ImportLegacyFrontedPackage()),Btn("新建布局包",()=>{try{var created=FrontedPackageWorkspace.CreateDefault(InstalledPackageStore,ResourceRoot,"自定义布局");ActivateInstalledPackage(created.Root);}catch(Exception ex){Report(ex.Message);}})),
   Box("column",list.Select(p=>Box("card",Row(Tx(p.Name,"title"),Tx(p.WindowCount+" 个窗口","subtitle"),Tx(packageDir.Value==p.Path?"当前启用":"")),
     Row(Btn("启用",()=>ActivateInstalledPackage(p.Path),packageDir.Value==p.Path?"btn btn-primary":"btn"),Btn("重命名",()=>RenameInstalledPackage(p.Path,p.Name)),Btn("复制",()=>_ = DuplicateInstalledPackage(p.Path,p.Name+" 副本")),Btn("归档",()=>Confirm("归档布局包","不会删除原始 BPUI；移至本地归档。",()=>ArchiveInstalledPackage(p.Path))),Btn("导出",()=>ExportEntirePackage(p.Path,p.Name))))).ToArray()));
 }
 void ExportEntirePackage(string path,string name){if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  string output=Path.Combine(AppConstants.AppOutputPath,"Exports",name.Replace('/','_').Replace('\\','_')+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".bpui");
  ShowModal(()=>Box("column",Tx("导出布局包","heading"),Field(output,s=>output=s),Row(Btn("取消",CloseModal),Btn("另存",()=>{try{var pkg=FrontedPackage.LoadDirectory(path);var window=pkg.Windows.FirstOrDefault()??throw new InvalidOperationException("布局包无窗口");var file=Path.GetFullPath(output);if(!file.EndsWith(".bpui",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请选择 .bpui");Directory.CreateDirectory(Path.GetDirectoryName(file)!);FrontedPackageExport.SaveAllNew(file,pkg,key=>LoadEditedLayout(key,pkg),key=>EditedBehaviorPath(key,pkg));CloseModal();Report("已导出："+file);}catch(Exception e){Report(e.Message);}}))));
 }
 void CreateCustomFrontedWindow(){if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  string key="CustomWindow"+DateTime.Now.ToString("HHmmss"),name="自定义窗口",width="720",height="400";
  ShowModal(()=>Box("column",Tx("创建自定义前台窗口","heading"),Tx("窗口 ID"),Field(key,s=>key=s),Tx("显示名称"),Field(name,s=>name=s),
   Row(Field(width,s=>width=s),Field(height,s=>height=s)),Row(Btn("取消",CloseModal),Btn("创建",()=>{
    try{var workspace=EnsureEditablePackage();workspace.AddCustomWindow(key,name,double.Parse(width,CultureInfo.InvariantCulture),double.Parse(height,CultureInfo.InvariantCulture));CloseModal();InvalidateWebLayout();Refresh();OpenNativeLayoutEditor(key);}catch(Exception ex){Report(ex.Message);}
   },"btn btn-primary"))));
 }
 Node CustomFrontedWindowsCard(){
  if(NeoApplication.CaptureTest||string.IsNullOrEmpty(packageDir.Value))return Card("自定义窗口",Btn("创建窗口",CreateCustomFrontedWindow));
  try{
   var pkg=FrontedPackage.LoadDirectory(packageDir.Value);var entries=pkg.Manifest.Get("Content").Items("CustomWindows").Select(item=>item.Str("Window")).Where(k=>k is not null).Select(k=>k!).ToArray();
   return Card("自定义窗口",Btn("创建窗口",CreateCustomFrontedWindow),Box("column",entries.Select(key=>Row(RawText(pkg.OpenLayout(key,isBo3.Value).DisplayName(),"title"),Btn("开启",()=>OpenFront(key)),Btn("关闭",()=>CloseFront(key)),Btn("编辑",()=>OpenNativeLayoutEditor(key)),Btn("移除",()=>Confirm("移除自定义窗口","将文档与行为保存到归档。",()=>{try{DestroyFront(key);new FrontedPackageWorkspace(pkg.Root).RemoveCustomWindow(key);InvalidateWebLayout();Refresh();}catch(Exception e){Report(e.Message);}})))).ToArray()));
  }catch(Exception e){return Card("自定义窗口",Tx(e.Message));}
 }
 async Task ImportPackageResources(){if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  try{var selection=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择图片或字体资源",AllowMultiple=true});if(!selection.IsOk)return;
   var paths=selection.Value?.Where(f=>f.Path is not null).Select(f=>f.Path!).ToArray()??[];if(paths.Length==0)return;
   var scope=EnsureEditablePackage();var items=await Task.Run(()=>paths.Select(scope.ImportResource).ToArray());
   Root?.Host?.Dispatcher?.Post(()=>{InvalidateWebLayout();Refresh();Report("已导入 "+items.Length+" 个资源，URI 可在资源管理中复制");});
  }catch(Exception ex){Root?.Host?.Dispatcher?.Post(()=>Report(ex.Message));}
 }
 Node FrontedResourceManagerCard(){
  if(NeoApplication.CaptureTest||string.IsNullOrEmpty(packageDir.Value))return Card("布局资源与字体",Btn("导入资源",()=>_ = ImportPackageResources()));
  try{
   var workspace=new FrontedPackageWorkspace(packageDir.Value);var items=workspace.Resources();var resolver=workspace.Package.CreateResourceResolver(ResourceRoot);
   return Card("布局资源与字体",Row(Btn("导入图片/字体",()=>_ = ImportPackageResources()),Tx(items.Count+" 个资源")),Box("column",items.Select(item=>Row(
    item.Kind=="Image"&&resolver.Resolve(item.Uri) is {} p?Pic(p,40,40):Tx("字体（URI 后加 #字体族名）"),
    Field(item.Uri,_=>{}),Btn("移除",()=>Confirm("移除资源","只有无布局引用的资源才能归档。",()=>{try{var pkg=workspace.Package;var overrides=pkg.Windows.SelectMany(w=>new[]{ReadOverride(w.Window,pkg.PackageId),EditedBehaviorPath(w.Window,pkg)}).Where(p=>p!=null).Select(p=>p!).ToArray();workspace.RemoveResource(item.Id,overrides);InvalidateWebLayout();Refresh();}catch(Exception ex){Report(ex.Message);}})))).ToArray()));
  }catch(Exception ex){return Card("布局资源与字体",Tx(ex.Message));}
 }

 IReadOnlyList<InstalledPack> ArchivedPackages(){
  var archive=Path.Combine(AppConstants.AppDataPath,"FrontedPackagesArchive");if(NeoApplication.CaptureTest||!Directory.Exists(archive))return [];
  var result=new List<InstalledPack>();
  foreach(var dir in Directory.EnumerateDirectories(archive).Take(256)){
   var layout=Path.Combine(dir,"layout");var manifest=Path.Combine(layout,"manifest.json");if(!File.Exists(manifest)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0||new FileInfo(manifest).Length>1024*1024)continue;
   try{using var document=JsonDocument.Parse(File.ReadAllText(manifest));var j=document.RootElement;if(j.Str("PackageId") is {} id)result.Add(new(layout,j.Str("Name")??id,id,j.Get("Content").Items("Layouts").Count()+j.Get("Content").Items("CustomWindows").Count()));}catch(Exception){}
  }return result;
 }
 void RestoreArchivedPackage(string layout){if(OriginalTourActive){Report("教程不修改、导入或导出真实布局包");return;}
  try{
   var archive=Path.GetFullPath(Path.Combine(AppConstants.AppDataPath,"FrontedPackagesArchive")).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
   var parent=Path.GetDirectoryName(Path.GetFullPath(layout))??throw new InvalidDataException("Invalid archive");
   if(!parent.StartsWith(archive,StringComparison.OrdinalIgnoreCase)||(File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid archive");
   _=FrontedPackage.LoadDirectory(layout);Directory.CreateDirectory(InstalledPackageStore);var target=Path.Combine(InstalledPackageStore,Guid.NewGuid().ToString("N"));Directory.Move(parent,target);Refresh();Report("布局包已恢复至已安装列表");
  }catch(Exception ex){Report(ex.Message);}
 }
 Node ArchivedFrontedPackagesCard()=>Card("已归档布局包",Box("column",ArchivedPackages().Select(p=>Row(Tx(p.Name),Btn("恢复",()=>RestoreArchivedPackage(p.Path)))).ToArray()));

}


