using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using neo_bpsys_wpf.Core;
using neo_bpsys_wpf.Core.Services.Viewer3D;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 Viewer3DService? viewer3D;
 CancellationTokenSource? viewer3DOperation;
 Task? viewer3DTask;
 readonly State<string> viewer3DPort=new("9090"),viewer3DStatus=new("未启动"),viewer3DCount=new("");
 readonly State<bool> viewer3DBusy=new(false);
 readonly State<int> viewer3DRevision=new(0);
 string Viewer3DAssetRoot(){
   var candidate=Path.Combine(AppContext.BaseDirectory,"Viewer3D","wwwroot");if(Directory.Exists(candidate))return candidate;
   for(var d=new DirectoryInfo(AppContext.BaseDirectory);d!=null;d=d.Parent){candidate=Path.Combine(d.FullName,"Plugins","Viewer3D","wwwroot");if(Directory.Exists(candidate))return candidate;}
   throw new DirectoryNotFoundException("3DViewerIDV 原版 Web 资源未部署。");
 }
 Viewer3DService GetViewer3D(){
   if(viewer3D!=null)return viewer3D;
   var service=new Viewer3DService(Viewer3DAssetRoot(),Path.Combine(AppConstants.AppDataPath,"PluginConfigs","3DViewerIDV","wwwroot"));
   viewer3D=service;viewer3DPort.Value=service.ReadPort().ToString(System.Globalization.CultureInfo.InvariantCulture);
   return service;
 }
 void UpdateViewer3DPicks(){if(viewer3D?.Running==true)viewer3D.UpdatePicks(liveShared.CurrentGame,liveGuidance.GetRuntimeSnapshot());}
 internal bool IsViewer3DAllocated=>viewer3D!=null;
 internal bool IsViewer3DRunning=>viewer3D?.Running==true;
 internal async Task CloseViewer3DAsync(){
   liveFrontChanged-=UpdateViewer3DPicks;var svc=viewer3D;var work=viewer3DTask;viewer3D=null;try{viewer3DOperation?.Cancel();}catch(ObjectDisposedException){}
   if(svc!=null)await svc.DisposeAsync();if(work!=null)try{await work;}catch{}
   viewer3DOperation=null;viewer3DTask=null;viewer3DBusy.Value=false;viewer3DStatus.Value="已停止";viewer3DRevision.Value++;
 }
 internal void CloseViewer3D()=>_=CloseViewer3DAsync();
 void Viewer3DOnUi(Action action){if(Root?.Host?.Dispatcher is {} dispatcher)dispatcher.Post(action);}
 void Viewer3DStart(){
   try{
    if(!Viewer3DExtensionEnabled||viewer3DBusy.Peek())return;var s=GetViewer3D();
    if(!int.TryParse(viewer3DPort.Value,out int port)||port is <1024 or >65535)throw new InvalidDataException("端口范围 1024–65535");
    s.UpdatePicks(liveShared.CurrentGame,liveGuidance.GetRuntimeSnapshot());s.Start(port);liveFrontChanged-=UpdateViewer3DPicks;liveFrontChanged+=UpdateViewer3DPicks;
    viewer3DStatus.Value="服务已启动，仅本机访问";viewer3DRevision.Value++;
   }catch(Exception e){viewer3DStatus.Value="启动失败："+e.Message;}
 }
 async Task Viewer3DStop(){
   liveFrontChanged-=UpdateViewer3DPicks;if(viewer3D is {} s)await s.StopAsync();viewer3DStatus.Value="已停止";viewer3DRevision.Value++;
 }
 async Task Viewer3DChoose(string action){
  if(viewer3DBusy.Peek()||!Viewer3DExtensionEnabled)return;
  var s=GetViewer3D();var glb=action is "scene-in" or "scene-out";var save=action is "scene-out" or "settings-out";
  var options=new FilePickerOptions{Title=save?"导出 "+(glb?"场景":"设置"):"导入 "+(glb?"GLB 场景":"JSON 设置"),AllowMultiple=false,DefaultExtension=glb?"glb":"json",SuggestedFileName=save?(glb?"scene.glb":"viewer_settings.json"):null};
  var type=new FilePickerFileType(glb?"GLB (*.glb)":"JSON (*.json)");type.Patterns.Add(glb?"*.glb":"*.json");options.FileTypes.Add(type);
  using var cts=new CancellationTokenSource();viewer3DOperation=cts;viewer3DBusy.Value=true;
  try{
   if(save){var result=await Platform.Files.PickSaveFileAsync(options,cts.Token);if(!result.IsOk||result.Value?.Path is not {} path)return;if(action=="scene-out")await s.ExportSceneAsync(path,cts.Token);else await s.ExportSettingsAsync(path,cts.Token);}
   else{var result=await Platform.Files.PickFilesAsync(options,cts.Token);if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} path)return;if(action=="scene-in")await s.ImportSceneAsync(path,cts.Token);else await s.ImportSettingsAsync(path,cts.Token);}
   Viewer3DOnUi(()=>{if(ReferenceEquals(s,viewer3D))viewer3DStatus.Value=save?"已导出":"已导入；请刷新浏览器预览";});
  }catch(OperationCanceledException){}catch(Exception ex){Viewer3DOnUi(()=>{if(ReferenceEquals(s,viewer3D))viewer3DStatus.Value="操作失败："+ex.Message;});}
  finally{Viewer3DOnUi(()=>{if(ReferenceEquals(cts,viewer3DOperation)){viewer3DOperation=null;viewer3DBusy.Value=false;viewer3DRevision.Value++;}});}
 }
 async Task Viewer3DDownload(){
  if(!Viewer3DExtensionEnabled||viewer3DBusy.Peek())return;var s=GetViewer3D();
  using var cts=new CancellationTokenSource();viewer3DOperation=cts;viewer3DBusy.Value=true;
  try{
   var downloader=new Viewer3DDownloader(s.DataRoot,s.CatalogPath);
   var progress=new Progress<Viewer3DDownloadProgress>(p=>Viewer3DOnUi(()=>{if(ReferenceEquals(s,viewer3D))viewer3DCount.Value=$"已完成 {p.Completed+p.AlreadyPresent}/{p.Total}，失败 {p.Failed}，{p.Current}";}));
   var result=await downloader.DownloadAllAsync(progress,cts.Token);
   Viewer3DOnUi(()=>{if(ReferenceEquals(s,viewer3D)){viewer3DCount.Value=$"已完成 {result.Completed+result.AlreadyPresent}/{result.Total}，失败 {result.Failed}";UpdateViewer3DPicks();}});
  }catch(OperationCanceledException){Viewer3DOnUi(()=>{if(ReferenceEquals(s,viewer3D))viewer3DCount.Value="已取消下载";});}
   catch(Exception ex){Viewer3DOnUi(()=>{if(ReferenceEquals(s,viewer3D))viewer3DCount.Value="下载失败："+ex.Message;});}
  finally{Viewer3DOnUi(()=>{if(ReferenceEquals(cts,viewer3DOperation)){viewer3DOperation=null;viewer3DBusy.Value=false;}});}
 }
 Node Viewer3DPage(){
   if(!Viewer3DExtensionEnabled)return Card("3DViewerIDV",Tx("扩展已关闭"));
   _=viewer3DRevision.Value;Viewer3DService s;try{s=GetViewer3D();}catch(Exception ex){return Card("3DViewerIDV",Tx(ex.Message));}
   var running=s.Running;var busy=viewer3DBusy.Value;
   Node Button(string id,string name,Action invoke,bool enabled=true)=>new F.Button(name,_=>invoke()){Id=id,IsEnabled=enabled};
   var address=s.Address?.ToString()??"未启动";
   return Box("column",
    Tx("3DViewerIDV","heading"),Tx("原版三维角色与场景直播。与当前比赛 BP 同步，支持本地预览、场景编辑和 OBS 浏览器源。","subtitle"),
    Card("本地 3D 渲染服务",Row(Tx("监听端口"),new FrontedInputField{TargetId="Viewer3DPort",Value=viewer3DPort.Value,Changed=v=>viewer3DPort.Value=v,InputStyle="width:120px;",MaxLength=5},Button("Viewer3DStart","启动",Viewer3DStart,!running&&!busy),Button("Viewer3DStop","停止",()=>_=Viewer3DStop(),running)),Tx(viewer3DStatus.Value,"subtitle"),
       Tx("OBS 浏览器源：" + address,"subtitle"),new FrontedInputField{TargetId="Viewer3DAddress",Value=running?address:"",Changed=_=>{},InputStyle="width:100%;",MaxLength=400},
       Row(Button("Viewer3DPreview","打开直播预览",()=>{if(s.Address is {} url)_=Platform.Launcher.LaunchUriAsync(url);},running),Button("Viewer3DEditor","打开原版场景编辑器",()=>{if(s.EditorAddress is {} url)_=Platform.Launcher.LaunchUriAsync(url);},running))),
    Card("场景与设置",Tx("导入 GLB 场景、导出场景和 JSON 设置。编辑器包含灯光、摄像机、材质、槽位、关键帧、触发规则及资产。","subtitle"),
       Row(Button("Viewer3DSceneImport","导入 GLB",()=>viewer3DTask=Viewer3DChoose("scene-in"),!busy),Button("Viewer3DSceneExport","导出场景",()=>viewer3DTask=Viewer3DChoose("scene-out"),!busy),Button("Viewer3DDefaultScene","恢复内置场景",()=>{try{s.UseDefaultScene();viewer3DStatus.Value="已恢复内置场景；刷新浏览器";}catch(Exception ex){viewer3DStatus.Value=ex.Message;}},!busy)),
       Row(Button("Viewer3DSettingsImport","导入设置",()=>viewer3DTask=Viewer3DChoose("settings-in"),!busy),Button("Viewer3DSettingsExport","导出设置",()=>viewer3DTask=Viewer3DChoose("settings-out"),!busy))),
    Card("角色模型",Tx("从原版目录指定的网易 CDN 下载；不随软件预装角色模型。请仅下载及使用你有权限使用的素材。","subtitle"),Tx(viewer3DCount.Value,"subtitle"),
       Row(Button("Viewer3DRefreshCount","检查模型",()=>{try{var c=new Viewer3DDownloader(s.DataRoot,s.CatalogPath).Counts();viewer3DCount.Value=$"监管者 {c.DownloadedHunters}/{c.TotalHunters}，求生者 {c.DownloadedSurvivors}/{c.TotalSurvivors}";}catch(Exception ex){viewer3DCount.Value=ex.Message;}},!busy),Button("Viewer3DDownload","下载全部角色",()=>viewer3DTask=Viewer3DDownload(),!busy),Button("Viewer3DCancel","取消",()=>viewer3DOperation?.Cancel(),busy))));
 }
}
