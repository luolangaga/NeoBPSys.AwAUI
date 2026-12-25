using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
using System.Runtime.InteropServices;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    Window? regionEditorWindow,regionExampleWindow;
    SmartBpRegionEditorWindow? regionEditorView;
    bool openingRegionEditor;
    public UIRoot? RegionEditorTargetRoot=>regionEditorView?.RenderRoot;
    void CloseOcrRegionEditor(){regionEditorWindow?.Close();}
    [StructLayout(LayoutKind.Sequential)]struct RegionMonitorRect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct RegionMonitorInfo{public uint Size;public RegionMonitorRect Monitor,Work;public uint Flags;}
    [LibraryImport("user32.dll",EntryPoint="MonitorFromWindow")]private static partial nint RegionMonitorFromWindow(nint hwnd,uint flags);
    [LibraryImport("user32.dll",EntryPoint="GetMonitorInfoW")][return:MarshalAs(UnmanagedType.Bool)]private static partial bool RegionGetMonitorInfo(nint monitor,ref RegionMonitorInfo info);
    [LibraryImport("user32.dll",EntryPoint="GetDpiForWindow")]private static partial uint RegionGetWindowDpi(nint hwnd);
    (double Width,double Height) RegionWorkArea(){
       if(OperatingSystem.IsWindows()&&HostWindow?.Host?.Window.TryGetPlatformHandle() is {IsValid:true,HandleDescriptor:"HWND"} handle){
         var info=new RegionMonitorInfo{Size=(uint)Marshal.SizeOf<RegionMonitorInfo>()};var mon=RegionMonitorFromWindow(handle.Handle,2);
         if(mon!=0&&RegionGetMonitorInfo(mon,ref info)){double scale=Math.Max(96,RegionGetWindowDpi(handle.Handle))/96d;return((info.Work.Right-info.Work.Left)/scale,(info.Work.Bottom-info.Work.Top)/scale);}
       }
       return(1440,852);
    }
    async Task<SmartBpEditorImage?> PickNewRegionImage(CancellationToken token){
       token.ThrowIfCancellationRequested();var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择本地/合成 BP 预览图（PNG/BMP）",AllowMultiple=false});token.ThrowIfCancellationRequested();
       return result.IsOk&&result.Value?.FirstOrDefault()?.Path is {} f?await SmartBpEditorImage.LoadAsync(f,token):null;
    }
    async Task<SmartBpRecognitionLayoutProfile?> ImportNewRegionProfile(CancellationToken token){
       token.ThrowIfCancellationRequested();var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入原版兼容的 OCR 区域 JSON",AllowMultiple=false});token.ThrowIfCancellationRequested();return result.IsOk&&result.Value?.FirstOrDefault()?.Path is {} f?SmartBpRegionProfileCodec.ReadFile(f):null;
    }
    async Task<string?> ExportNewRegionProfile(SmartBpRecognitionLayoutProfile profile,CancellationToken token){
       token.ThrowIfCancellationRequested();var result=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="选择区域配置的保存目录"});token.ThrowIfCancellationRequested();if(!result.IsOk||result.Value?.Path is not {} dir)return null;
       var file=Path.Combine(dir,"BpRecognitionLayoutProfile-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]+".json");SmartBpRegionProfileCodec.SaveNew(file,profile);return "已另存为："+file;
    }
    Task<SmartBpEditorContactResult> TestNewRegionContactSheet(OcrFrame frame,SmartBpRecognitionLayoutProfile layout,CancellationToken token){
       string models=ocrModelFolder.Value,lang=ocrLanguages.Value,lib=ocrLibraryPath.Value;var providerChoice=CaptureOcrProviderChoice();return Task.Run(async()=>{
          var sheet=SmartBpOcrContactSheetBuilder.Build(frame,layout,Enum.GetValues<SmartBpRecognitionRegion>());using var engine=CreateSelectedOcrEngine(models,lang,lib,providerChoice);var result=await engine.RecognizeAsync(sheet.Frame,cancellationToken:token);var mapped=SmartBpOcrContactSheetMapper.MapLinesToRegions(result,sheet.Regions,out int unmapped);
          return new SmartBpEditorContactResult(ImageSource.FromBytes(OcrFramePreview.Encode(sheet.Frame)),"未映射文字："+unmapped+"\n"+string.Join("\n",mapped.Select(k=>BpRegionLabel(k.Key)+"："+k.Value.FullText)));
       },token);
    }
    async Task OpenOcrRegionEditorAsync(bool useExample=false){
       if(regionEditorWindow is {} existing){if(!NeoApplication.CaptureTest)existing.Activate();return;}
       if(openingRegionEditor)return;
       bool tutorial=OriginalTourActive;
       if(!tutorial&&(ocrBusy.Value||forceSyncBusy.Value)){Report("请先停止当前识别，再编辑识别区域。");return;}
       if(HostWindow is not {} owner)return;
       openingRegionEditor=true;
       try{
          SmartBpEditorImage? image;
          if(!tutorial){previewCaptureCancel?.Cancel();if(previewCaptureLoop is {} previousPreview)try{await previousPreview;}catch(OperationCanceledException){}}
          if(tutorial||useExample||NeoApplication.CaptureTest)image=SmartBpEditorImage.FromExample();
          else{
            // The original opens on a single frozen frame. Stop preview from refreshing while the editor is visible.
            if(lastOcrCaptureFrame is {} cached)image=SmartBpEditorImage.FromFrame(cached);
            else if(selectedGameWindow is {} selected){
               using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
               using var wgc=ocrUseWgc.Value?new WgcSelectedWindowFrameSource(selected):null;
               ISelectedFrameSource source=wgc is null?new ExplicitWindowFrameSource(selected):wgc;
               while(true){try{image=SmartBpEditorImage.FromFrame(await source.CaptureSelectedAsync(timeout.Token));break;}catch(NoFreshWgcFrameException){await Task.Delay(150,timeout.Token);}}
            }else image=await PickNewRegionImage(CancellationToken.None);
          }
          if(image==null||tutorial!=OriginalTourActive||(!tutorial&&(ocrBusy.Value||forceSyncBusy.Value))||!ReferenceEquals(owner,HostWindow))return;
          var area=RegionWorkArea();var dims=SmartBpRegionEditorDraft.CalculateWindow(image.Gray.Width,image.Gray.Height,area.Width,area.Height);
          var draft=new SmartBpRegionEditorDraft(ocrLayoutProfile);
          var title=SmartBpRegionEditorStrings.Get(locale.Peek(),"Title")??"识别区域编辑";
          var window=new Window(new WindowOptions{Title=title,Size=new Size((float)dims.WindowWidth,(float)dims.WindowHeight),MinWidth=(float)Math.Min(600,area.Width),MinHeight=(float)Math.Min(420,area.Height),Resizable=true,Decorations=WindowDecorations.ExtendClientArea,ShowActivated=!NeoApplication.CaptureTest,ShowInTaskbar=!NeoApplication.CaptureTest,CanActivate=!NeoApplication.CaptureTest,StartupLocation=NeoApplication.CaptureTest?WindowStartupLocation.Manual:WindowStartupLocation.CenterOwner,Position=NeoApplication.CaptureTest?new Point(-7000,-4500):null});
          var view=new SmartBpRegionEditorWindow{Draft=draft,InitialImage=image,InitialScale=dims.Scale,ThemeDark=()=>dark.Peek(),Locale=locale.Peek(),IsTutorial=tutorial,
            BuildTour=BuildOriginalTourStep,MeasureTour=OriginalStepMeasure,
            PickImage=tutorial?null:PickNewRegionImage,Import=tutorial?null:ImportNewRegionProfile,Export=tutorial?null:ExportNewRegionProfile,RecognizeContact=tutorial?null:TestNewRegionContactSheet,
            Save=result=>{
               if(tutorial!=OriginalTourActive)throw new InvalidOperationException("编辑会话已失效。");
               if(tutorial){if(originalTourScratch is not {} scratch)throw new InvalidOperationException("教程编辑会话已关闭。");SmartBpRegionEditorDraft.SaveAtomic(Path.Combine(scratch,"OcrLayout-"+Guid.NewGuid().ToString("N")+".json"),result);isolatedTourOcrProfile=SmartBpRegionProfileCodec.Clone(result);}
               else{if(ocrBusy.Value||forceSyncBusy.Value)throw new InvalidOperationException("请先停止识别。");SmartBpRegionEditorDraft.SaveAtomic(OcrProfileDefaultPath,result);liveOcrLayoutProfile=SmartBpRegionProfileCodec.Clone(result);}
               regionEditorStatus.Value=tutorial?"已保存教程练习配置（真实配置未改变）":"已保存识别区域，下一次识别使用新配置。";window.Close();
            },Cancel=()=>window.Close()};
          regionEditorWindow=window;regionEditorView=view;if(tutorial)isolatedTourRegionWindow=window;window.Content=view;
          window.Closed+=_=>{if(ReferenceEquals(regionEditorWindow,window)){regionEditorWindow=null;regionEditorView=null;}if(ReferenceEquals(isolatedTourRegionWindow,window))isolatedTourRegionWindow=null;};
          openingRegionEditor=false;
          await window.ShowDialogAsync(owner);
       }catch(OperationCanceledException){if(!tutorial)Report("已取消或当前帧未能及时取得，请重试。 ");}
       catch(Exception e){if(!tutorial)Report("打开识别区域编辑器失败："+e.Message);else regionEditorStatus.Value=e.Message;}
       finally{openingRegionEditor=false;}
    }
    void ResetNativeOcrRegionProfile(){
       if(ocrBusy.Value||forceSyncBusy.Value)return;
       try{if(OriginalTourActive){isolatedTourOcrProfile=SmartBpNativeService.ReadDefaultLayout();regionEditorStatus.Value="已还原教程配置";return;}
         var result=SmartBpNativeService.ReadDefaultLayout();if(File.Exists(OcrProfileDefaultPath))File.Delete(OcrProfileDefaultPath);liveOcrLayoutProfile=result;regionEditorStatus.Value="已恢复原版识别区域";}
       catch(Exception e){Report(e.Message);}
    }
    async Task ShowNativeOcrRegionExample(){
       if(OriginalTourActive){await OpenOcrRegionEditorAsync(true);return;}if(regionExampleWindow is {} existing){if(!NeoApplication.CaptureTest)existing.Activate();return;}if(HostWindow is not {} owner)return;
       try{var image=SmartBpEditorImage.FromExample();var area=RegionWorkArea();var width=Math.Min(area.Width,Math.Max(540,Root?.ViewportSize.Width??900));var height=Math.Min(area.Height,width*image.Gray.Height/image.Gray.Width+35);
         var w=new Window(new WindowOptions{Title="BP 识别区域示例",Size=new Size((float)width,(float)height),Resizable=false,StartupLocation=NeoApplication.CaptureTest?WindowStartupLocation.Manual:WindowStartupLocation.CenterOwner,Position=NeoApplication.CaptureTest?new Point(-7000,-4500):null,ShowActivated=!NeoApplication.CaptureTest,ShowInTaskbar=!NeoApplication.CaptureTest});regionExampleWindow=w;w.Content=new Image{Source=image.Visual,Style="width:100%;height:100%;object-fit:contain;"};w.Closed+=_=>{if(ReferenceEquals(regionExampleWindow,w))regionExampleWindow=null;};await w.ShowDialogAsync(owner);
       }catch(Exception e){Report("无法显示原版示例："+e.Message);}
    }
    Node SmartBpRegionEditorCard()=>Card("识别区域设置",Row(TourTarget(Btn("自定义七个识别区",()=>_ = OpenOcrRegionEditorAsync()),"SmartBpExpandRegions"),Btn("使用示例图编辑",()=>_ = OpenOcrRegionEditorAsync(true)),Btn("查看原版示例",()=>_ = ShowNativeOcrRegionExample()),Btn("恢复原版",()=>Confirm("恢复原版识别区域","恢复原版默认区域配置，当前自定义配置将被替换。",ResetNativeOcrRegionProfile))),TourTarget(Tx(regionEditorStatus.Value,"subtitle"),"SmartBpRegionStatus"));
}
